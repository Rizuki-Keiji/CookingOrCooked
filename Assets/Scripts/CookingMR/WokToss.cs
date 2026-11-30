using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Nasi goreng wok toss. A wok with seasoned rice ('wok_kecap', or 'wok_crowded' with too much rice) on a LIT burner:
    // flick the wok up and bring it back down to toss the rice. Each toss on a hot wok fries the rice.
    //  - Low heat (< tossHotTemp) or a crowded wok makes the rice soggy.
    //  - Leaving it on high heat without tossing scorches it, and in the end it burns.
    //  - Tipping the wok too far spills rice (mess).
    public class WokToss : MonoBehaviour
    {
        public static readonly HashSet<string> TossIds = new HashSet<string> { "wok_kecap", "wok_crowded" };
        public const string ResultId = "nasi_goreng_wok";

        public int tossesNeeded = 8, tossesNeededCrowded = 12;
        public float tossUpSpeed = 0.5f, tossWindow = 0.8f;
        public float tossHotTemp = 150f, soggyTemp = 125f, scorchTemp = 235f, scorchAfterSeconds = 4f;
        [Range(0, 1)] public float spillTiltDot = 0.35f;

        class State
        {
            public Vector3 lastPos; public float vy, armedAt = -1f, lastToss, lastSpill, progress, soggy, scorch;
            public int tosses, spills; public bool warnedScorch, warnedSoggy; public TextMeshPro label;
        }
        readonly Dictionary<CookingItem, State> states = new Dictionary<CookingItem, State>();
        static WokToss s_Inst;
        void OnEnable() { s_Inst = this; }

        // Spatula alternative (SpatulaSystem): a quick scoop-and-turn through the rice counts as a toss
        public static void SpatulaToss(CookingItem wok)
        {
            if (s_Inst == null || wok == null || !s_Inst.states.TryGetValue(wok, out var s)) return;
            var heat = wok.GetComponent<PanHeat>();
            s_Inst.CountToss(wok, s, heat != null ? heat.FoodTemp : 22f);
        }

        void CountToss(CookingItem it, State s, float temp)
        {
            bool crowded = it.Id == "wok_crowded";
            int needed = crowded ? tossesNeededCrowded : tossesNeeded;
            s.armedAt = -1f; s.lastToss = Time.time; s.tosses++;
            bool hot = temp >= tossHotTemp;
            s.progress += (hot ? 1f : 0.4f) / needed;
            if (!hot) s.soggy += crowded ? 0.09f : 0.06f;
            else s.soggy = Mathf.Max(0f, s.soggy - 0.02f);
            CookingAudio.Play(Sfx.Ding, it.transform.position, 0.15f);
        }

        // Wok with rice on the stove: no "Nothing to do" message (the toss handles it)
        public static bool Handles(CookingItem a, CookingItem b)
        {
            if (a == null || b == null) return false;
            return (TossIds.Contains(a.Id) && b.Id == "stove") || (TossIds.Contains(b.Id) && a.Id == "stove");
        }

        void Update()
        {
            var cm = CookingManager.Instance; var mm = MissionManager.Instance;
            if (cm == null || mm == null) return;
            if (!mm.InMission) { Clear(); return; }

            var seen = new HashSet<CookingItem>();
            foreach (var it in cm.LiveItems.ToArray())
            {
                if (it == null || !TossIds.Contains(it.Id)) continue;
                seen.Add(it);
                if (!states.TryGetValue(it, out var s)) states[it] = s = NewState(it);
                Step(it, s, cm, mm);
            }
            foreach (var k in new List<CookingItem>(states.Keys))
                if (k == null || !seen.Contains(k)) { if (states[k].label != null) Destroy(states[k].label.gameObject); states.Remove(k); }
        }

        State NewState(CookingItem it)
        {
            var s = new State { lastPos = it.transform.position, lastToss = Time.time };
            s.label = RuntimeUI.Text(null, "WokTossLabel", it.transform.position, new Vector2(0.24f, 0.05f), 6.5f, TextAlignmentOptions.Center, 30);
            s.label.outlineWidth = 0.25f; s.label.outlineColor = Color.black;
            return s;
        }

        void Step(CookingItem it, State s, CookingManager cm, MissionManager mm)
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 p = it.transform.position;
            float vy = (p.y - s.lastPos.y) / dt;
            s.vy = Mathf.Lerp(s.vy, vy, 0.5f);
            s.lastPos = p;

            bool crowded = it.Id == "wok_crowded";
            var heat = it.GetComponent<PanHeat>();
            float temp = heat != null ? heat.FoodTemp : 22f;
            bool onHeat = StoveBurner.TotalFluxAt(p) > 0.02f || StoveBurner.TotalFluxAt(p + Vector3.down * 0.1f) > 0.02f;
            int needed = crowded ? tossesNeededCrowded : tossesNeeded;

            // Toss: quick lift, then back down
            if (s.armedAt < 0f && s.vy > tossUpSpeed) s.armedAt = Time.time;
            if (s.armedAt >= 0f)
            {
                if (Time.time - s.armedAt > tossWindow) s.armedAt = -1f;
                else if (s.vy < -0.15f && Time.time - s.lastToss > 0.25f) CountToss(it, s, temp);
            }

            // Tipping too far spills rice
            if (Vector3.Dot(it.transform.up, Vector3.up) < spillTiltDot && Time.time - s.lastSpill > 1.2f)
            {
                s.lastSpill = Time.time; s.spills++;
                MessTracker.AddDroppedFood();
                if (mm.Hud != null) mm.Hud.Flash("Rice spilled! Keep the wok more level when you toss.", new Color(1f, 0.6f, 0.4f), 3f);
            }

            // Sitting in a cool or crowded wok steams the rice: soggy
            if (temp < soggyTemp) s.soggy += dt * (crowded ? 0.02f : 0.01f);
            else if (crowded) s.soggy += dt * 0.006f;
            if (s.soggy > 0.5f && !s.warnedSoggy && mm.Hud != null)
            {
                s.warnedSoggy = true;
                mm.Hud.Flash(crowded ? "Too much rice in the wok - it's steaming and going soggy. Turn the heat up!" : "The rice is going soggy - turn the burner up and toss on high heat!", new Color(1f, 0.8f, 0.4f), 4f);
            }

            // High heat without tossing scorches it
            if (temp > scorchTemp && Time.time - s.lastToss > scorchAfterSeconds) s.scorch += dt * 0.12f;
            if (s.scorch > 0.35f && !s.warnedScorch && mm.Hud != null)
            {
                s.warnedScorch = true;
                mm.Hud.Flash("The rice is scorching - toss it!", new Color(1f, 0.5f, 0.3f), 4f);
            }
            s.soggy = Mathf.Clamp01(s.soggy);

            if (s.scorch >= 1f)
            {
                var burnt = cm.GetItem(DefaultCookingContent.BurntPan);
                if (burnt != null) { cm.Morph(it, burnt); mm.ReportRuined(DefaultCookingContent.BurntPan, burnt.displayName, "The nasi goreng burnt (no tossing on high heat)"); }
                return;
            }

            // Label above the wok
            var head = RuntimeUI.Head();
            s.label.transform.position = p + Vector3.up * 0.16f;
            if (head != null) s.label.transform.rotation = Quaternion.LookRotation(s.label.transform.position - head.position, Vector3.up);
            string tempCol = temp >= tossHotTemp ? (temp > scorchTemp ? "#FF6A3D" : "#7CFF8A") : "#FFD24A";
            s.label.text = $"Toss {Mathf.Min(needed, Mathf.FloorToInt(s.progress * needed + 0.001f))}/{needed}  <color={tempCol}>{temp:0}°C</color>" +
                           (onHeat ? "" : "  <color=#FFD24A>(off heat)</color>") +
                           "\n<size=75%><color=#BBBBBB>Watch the rice colour and the smoke</color></size>"; // doneness is hidden: look at it
            // Smoke you can read: light wisps once it's frying well, darker as it scorches
            float sm = s.scorch > 0.05f ? Mathf.Lerp(0.3f, 1f, Mathf.Clamp01(s.scorch)) : (onHeat && temp >= tossHotTemp && s.progress > 0.5f ? 0.18f : 0f);
            CookSmoke.Report(it, sm, Mathf.Clamp01(s.scorch * 1.2f));

            if (s.progress >= 1f) Finish(it, s, cm, mm);
        }

        void Finish(CookingItem it, State s, CookingManager cm, MissionManager mm)
        {
            float quality = Mathf.Clamp(100f - s.soggy * 55f - Mathf.Clamp01(s.scorch) * 35f - s.spills * 8f, 5f, 100f);
            var def = cm.GetItem(ResultId);
            if (s.label != null) Destroy(s.label.gameObject);
            states.Remove(it);
            if (def == null) return;
            var res = cm.Morph(it, def);
            if (res != null && s.scorch > 0.2f) res.SetCookTint(new Color(0.25f, 0.13f, 0.06f), Mathf.Clamp01(s.scorch) * 0.6f);
            string texture = s.soggy > 0.6f ? "soggy" : s.soggy > 0.3f ? "a bit soft" : "fluffy and dry";
            mm.ReportScore("Wok toss", Mathf.RoundToInt(quality * 1.5f), quality, $"{s.tosses} tosses, rice {texture}, scorched {Mathf.Clamp01(s.scorch) * 100f:0}%, spills {s.spills}");
            mm.ReportAction("Toss (stir-fry)", ResultId);
        }

        void Clear()
        {
            foreach (var s in states.Values) if (s.label != null) Destroy(s.label.gameObject);
            states.Clear();
        }
    }
}
