using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Spatula (sutil) for players who can't flip or toss with the pan itself. Works for every pan / wok food:
    //  - FLIP: slide the blade flat under the food (along the pan floor), lift it, then turn your wrist over the pan.
    //    The food leaves the blade with the turn and lands back in the pan upside down.
    //  - PLATE: lift the food on the blade, hold it over the plate and tilt the blade so it slides off.
    //    With no plating step running it is served with the pan's own plating recipe.
    //  - WOK TOSS: in a wok of rice on the toss step, a quick scoop-and-turn with the blade counts as a toss.
    public class SpatulaSystem : MonoBehaviour
    {
        public const string SpatulaId = "spatula";
        [Tooltip("How close (m) to the pan floor the blade has to be to get under the food")]
        public float underHeight = 0.022f;
        [Tooltip("Time (s) the blade must stay under the food before a lift picks it up")]
        public float underTime = 0.1f;
        [Tooltip("Blade speed (m/s) inside the wok that counts as a scoop for a toss")]
        public float wokScoopSpeed = 0.6f;

        class S
        {
            public Vector3 prevP; public Quaternion prevR, armedRot; public Vector3 vel; public bool has;
            public CookingItem underPan; public float underFor, armedUntil = -1f;
            public float wokPeakAt = -1f, lastWokToss;
        }
        readonly Dictionary<CookingItem, S> states = new Dictionary<CookingItem, S>();
        PanFlip[] pans = new PanFlip[0]; float rescan;

        void Update()
        {
            var cm = CookingManager.Instance;
            if (cm == null) return;
            if (Time.time > rescan) { rescan = Time.time + 0.4f; pans = FindObjectsByType<PanFlip>(FindObjectsSortMode.None); }
            var seen = new HashSet<CookingItem>();
            foreach (var it in cm.LiveItems)
            {
                if (it == null || it.Id != SpatulaId) continue;
                seen.Add(it);
                if (!states.TryGetValue(it, out var s)) states[it] = s = new S();
                Step(it, s);
            }
            foreach (var k in new List<CookingItem>(states.Keys)) if (k == null || !seen.Contains(k)) states.Remove(k);
        }

        void Step(CookingItem sp, S s)
        {
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Transform B = sp.transform; // blade centre at the pivot, blade normal = up, handle along +Z
            Vector3 bp = B.position;
            if (s.has) { Vector3 nv = (bp - s.prevP) / dt; if ((nv - s.vel).magnitude < 15f) s.vel = Vector3.Lerp(s.vel, nv, 0.5f); }
            s.prevP = bp; s.prevR = B.rotation; s.has = true;

            bool anyUnder = false;
            foreach (var pf in pans)
            {
                if (pf == null) continue;
                var pan = pf.GetComponent<CookingItem>();
                if (pan == null || pan.Definition == null) continue;
                var cs = pan.Shape;
                if (!cs.isContainer) continue;
                Transform T = pan.transform;
                Vector3 bl = T.InverseTransformPoint(bp);
                float br = new Vector2(bl.x, bl.z).magnitude;
                if (br > cs.rimRadius || bl.y > cs.rimY + 0.03f || bl.y < cs.floorY - 0.03f) continue; // blade not in this pan

                // Wok of rice on the toss step: scoop fast through the rice, then stop/turn = one toss
                if (WokToss.TossIds.Contains(pan.Id))
                {
                    float sp2 = s.vel.magnitude;
                    if (sp2 > wokScoopSpeed) s.wokPeakAt = Time.time;
                    else if (s.wokPeakAt > 0f && sp2 < wokScoopSpeed * 0.35f && Time.time - s.wokPeakAt < 0.5f && Time.time - s.lastWokToss > 0.35f)
                    {
                        s.wokPeakAt = -1f; s.lastWokToss = Time.time;
                        WokToss.SpatulaToss(pan);
                    }
                    continue;
                }

                // Where the food is
                var drop = FoodDrop.Get(pan);
                Vector3 fp; float fr;
                if (drop != null)
                {
                    if (drop.Phase != FoodDrop.State.InTool || drop.Carried) continue;
                    fp = drop.transform.position; fr = RadiusOf(drop.GetComponent<Renderer>());
                }
                else
                {
                    var food = pan.FoodRenderer;
                    if (food == null || !food.enabled || pan.Fluid != null || pan.Definition.food == FoodLook.None) continue;
                    fp = food.transform.position; fr = RadiusOf(food);
                }
                Vector3 fl = T.InverseTransformPoint(fp);
                bool flat = Vector3.Angle(B.up, T.up) < 45f;
                bool under = flat && bl.y < cs.floorY + underHeight && new Vector2(bl.x - fl.x, bl.z - fl.z).magnitude < fr * 0.8f + 0.01f;
                if (under)
                {
                    anyUnder = true;
                    if (s.underPan != pan) { s.underPan = pan; s.underFor = 0f; }
                    s.underFor += dt;
                    if (s.underFor >= underTime) { s.armedUntil = Time.time + 0.6f; s.armedRot = B.rotation; }
                }
                if (s.underPan == pan && Time.time < s.armedUntil)
                {
                    // Lifting the blade, or rolling the wrist, picks the food up on it
                    float lift = Vector3.Dot(s.vel, T.up);
                    float roll = Quaternion.Angle(s.armedRot, B.rotation);
                    if ((lift > 0.12f && bl.y > cs.floorY + underHeight * 0.6f) || roll > 35f)
                    {
                        s.armedUntil = -1f; s.underFor = 0f;
                        if (FoodDrop.Carry(pan, sp) != null) { UtensilHygiene.MarkDirty(sp, pan.Id); return; }
                    }
                }
            }
            if (!anyUnder) s.underFor = 0f;
        }

        static float RadiusOf(Renderer r) => r != null ? Mathf.Clamp(Mathf.Max(r.bounds.extents.x, r.bounds.extents.z), 0.02f, 0.12f) : 0.05f;
    }
}
