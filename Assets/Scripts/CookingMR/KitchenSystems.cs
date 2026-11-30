using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Shared helpers for the runtime FX (soft particle material, simple smoke/steam emitters)
    public static class FxUtil
    {
        static Texture2D s_Soft;
        public static Texture2D Soft()
        {
            if (s_Soft != null) return s_Soft;
            const int n = 32; s_Soft = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy)); a *= a;
                s_Soft.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            s_Soft.Apply(); return s_Soft;
        }

        public static void Tint(Renderer r, Color c, MaterialPropertyBlock mpb)
        {
            if (r == null) return;
            r.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c); r.SetPropertyBlock(mpb);
        }

        public static ParticleSystem Emitter(Transform parent, string name, Color c, float size, float speed, float life, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = life; main.startSpeed = speed; main.startSize = size; main.startColor = c;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = -0.01f; main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = radius;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.5f, 1, 1.6f));
            var pr = go.GetComponent<ParticleSystemRenderer>();
            var mat = RuntimeUI.MakeMaterial(Color.white);
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", Soft());
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", Soft());
            pr.material = mat;
            return ps;
        }

        public static void Rate(ParticleSystem ps, float rate) { if (ps == null) return; var em = ps.emission; em.rateOverTime = rate; }
    }

    // ---------------- Cleaning: mop + sponge wipe up puddles and give mess points back ----------------
    public class CleaningSystem : MonoBehaviour
    {
        public float mopRadius = 0.09f, spongeRadius = 0.06f;
        [Tooltip("mL soaked up per second while wiping")] public float mopRate = 60f, spongeRate = 30f;
        public float minWipeSpeed = 0.04f;
        readonly Dictionary<CookingItem, Vector3> last = new Dictionary<CookingItem, Vector3>();
        float flashAt;

        void Update()
        {
            var cm = CookingManager.Instance; if (cm == null) return;
            foreach (var it in cm.LiveItems)
            {
                if (it == null || (it.Id != "mop" && it.Id != "sponge")) continue;
                bool mop = it.Id == "mop";
                Vector3 tip = it.transform.position;
                if (mop)
                {
                    float half = (it.Definition != null ? it.Definition.size.y : 0.6f) * 0.5f;
                    Vector3 a = tip + it.transform.up * half, b = tip - it.transform.up * half;
                    tip = a.y < b.y ? a : b; // the mop head is the lower end
                }
                Vector3 prev = last.TryGetValue(it, out var lp) ? lp : tip; last[it] = tip;
                float speed = (tip - prev).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                if (speed < minWipeSpeed) continue; // you have to actually wipe
                float ml = (mop ? mopRate : spongeRate) * Time.deltaTime;
                float got = FluidBody.WipeSpilledNear(tip, mop ? mopRadius : spongeRadius, ml * 1e-6f) * 1e6f;
                if (got <= 0f) continue;
                MessTracker.AddCleaned(got);
                var mm = MissionManager.Instance;
                if (mm != null && mm.Hud != null && Time.time > flashAt)
                {
                    flashAt = Time.time + 1.5f;
                    mm.Hud.Flash($"Wiping up! {MessTracker.CleanedMl:0} mL cleaned (points back)", new Color(0.55f, 0.9f, 1f), 1.6f);
                }
            }
        }
    }

    // ---------------- Seasoning: shakers add up over time, taste test at the end ----------------
    public class SeasoningSystem : MonoBehaviour
    {
        public static SeasoningSystem Instance { get; private set; }
        [Tooltip("Salt doses: below = bland, above = too salty")] public float blandBelow = 1.5f, saltyAbove = 6f;
        public float dosePerSecond = 1.2f;
        public static readonly string[] SeasoningIds = { "salt", "pepper" };
        readonly Dictionary<string, float> doses = new Dictionary<string, float>();
        readonly Dictionary<CookingItem, Vector3> last = new Dictionary<CookingItem, Vector3>();
        float nextFlash;

        void Awake() { Instance = this; }
        public void ResetMission() { doses.Clear(); last.Clear(); }
        public float Dose(string id) => doses.TryGetValue(id, out var d) ? d : 0f;
        public void Add(string id, float amount) { doses[id] = Dose(id) + amount; }

        static bool IsSeasoning(string id) => System.Array.IndexOf(SeasoningIds, id) >= 0;

        void Update()
        {
            var mm = MissionManager.Instance; var cm = CookingManager.Instance;
            if (mm == null || cm == null || !mm.InMission) return;
            foreach (var it in cm.LiveItems)
            {
                if (it == null || !IsSeasoning(it.Id)) continue;
                Vector3 p = it.transform.position;
                Vector3 prev = last.TryGetValue(it, out var lp) ? lp : p; last[it] = p;
                float speed = (p - prev).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
                if (it.transform.up.y > -0.25f || speed < 0.12f) continue; // tipped over and shaken
                if (FoodBelow(p, cm) == null) continue;
                Add(it.Id, dosePerSecond * Time.deltaTime);
                if (Time.time > nextFlash && mm.Hud != null)
                {
                    nextFlash = Time.time + 1.2f;
                    float s = Dose("salt");
                    string level = s < blandBelow ? "still bland" : s > saltyAbove ? "TOO SALTY!" : "tasty";
                    mm.Hud.Flash($"{it.DisplayName}: {Dose(it.Id):0.0} shakes  ({level})", s > saltyAbove ? new Color(1f, 0.5f, 0.4f) : new Color(1f, 0.95f, 0.7f), 1.4f);
                }
            }
        }

        static CookingItem FoodBelow(Vector3 p, CookingManager cm)
        {
            foreach (var o in cm.LiveItems)
            {
                if (o == null || IsSeasoning(o.Id) || o.Id == "mop" || o.Id == "sponge" || o.Id == "knife") continue;
                Vector3 d = o.transform.position - p;
                if (d.y > 0.02f || d.y < -0.4f) continue;
                d.y = 0; if (d.magnitude < 0.13f) return o;
            }
            return null;
        }

        // Taste test: label + 0..100 score. 'applies' is false when the mission has no seasoning at all.
        public void Taste(MissionDefinition m, out bool applies, out string label, out int score, out float salt)
        {
            salt = Dose("salt");
            float pepper = Dose("pepper");
            applies = salt > 0f || pepper > 0f || (m != null && m.spawnableItemIds != null && m.spawnableItemIds.Contains("salt"));
            if (!applies) { label = "-"; score = 0; return; }
            if (salt < blandBelow) { label = "Bland"; score = Mathf.RoundToInt(30f + 30f * salt / blandBelow); }
            else if (salt > saltyAbove) { label = "Too salty"; score = Mathf.RoundToInt(Mathf.Max(10f, 60f - (salt - saltyAbove) * 15f)); }
            else { label = "Good"; float mid = (blandBelow + saltyAbove) * 0.5f; score = Mathf.RoundToInt(100f - Mathf.Abs(salt - mid) / (saltyAbove - blandBelow) * 20f); }
            if (pepper > 0.3f && pepper < 4f) score = Mathf.Min(100, score + 5);
        }
    }

    // ---------------- Oil & heat: shimmer, smoke, spatter onto hands and lenses ----------------
    public class OilHeatSystem : MonoBehaviour
    {
        public float shimmerTemp = 190f, spatterTemp = 215f, smokeTemp = 240f;
        public float spatterReachHead = 0.6f, spatterReachHand = 0.3f;
        public Color oilColor = new Color(0.95f, 0.82f, 0.35f, 0.7f);
        class PanFx { public ParticleSystem shimmer, smoke; public float nextSpatter, warnedAt = -99f; }
        readonly Dictionary<PanHeat, PanFx> fx = new Dictionary<PanHeat, PanFx>();
        PanHeat[] pans = new PanHeat[0]; float rescan;

        void Update()
        {
            if (Time.time > rescan) { rescan = Time.time + 0.5f; pans = FindObjectsByType<PanHeat>(FindObjectsSortMode.None); }
            var mm = MissionManager.Instance;
            foreach (var ph in pans)
            {
                if (ph == null) continue;
                var ci = ph.GetComponent<CookingItem>();
                if (ci == null || !ci.Id.Contains("pan") || ph.HasWater) continue;
                if (!fx.TryGetValue(ph, out var f))
                {
                    f = new PanFx();
                    f.shimmer = FxUtil.Emitter(ph.transform, "OilShimmer", new Color(1f, 0.95f, 0.8f, 0.18f), 0.035f, 0.08f, 0.5f, 0.07f);
                    f.smoke = FxUtil.Emitter(ph.transform, "OilSmoke", new Color(0.55f, 0.55f, 0.58f, 0.5f), 0.08f, 0.12f, 2.5f, 0.07f);
                    fx[ph] = f;
                }
                float t = ph.MaxZoneTemp;
                FxUtil.Rate(f.shimmer, t > shimmerTemp ? Mathf.Lerp(6f, 30f, Mathf.InverseLerp(shimmerTemp, smokeTemp, t)) : 0f);
                FxUtil.Rate(f.smoke, t > smokeTemp ? Mathf.Lerp(4f, 25f, Mathf.InverseLerp(smokeTemp, smokeTemp + 60f, t)) : 0f);
                if (t > smokeTemp && mm != null && mm.Hud != null && Time.time - f.warnedAt > 6f)
                {
                    f.warnedAt = Time.time;
                    mm.Hud.Flash("The oil is SMOKING! Turn the heat down or lift the pan.", new Color(1f, 0.55f, 0.35f), 3f);
                }
                if (t > spatterTemp && Time.time > f.nextSpatter)
                {
                    float k = Mathf.InverseLerp(spatterTemp, smokeTemp + 40f, t);
                    f.nextSpatter = Time.time + Mathf.Lerp(2.5f, 0.5f, k) * Random.Range(0.6f, 1.4f);
                    Spatter(ph.transform.position + Vector3.up * 0.03f, mm);
                }
            }
        }

        void Spatter(Vector3 pan, MissionManager mm)
        {
            bool hit = false; string where = null;
            var head = RuntimeUI.Head();
            if (head != null && Vector3.Distance(head.position, pan) < spatterReachHead && Random.value < 0.5f)
            {
                var lw = LensWetness.Ensure();
                if (lw != null) lw.AddAt(head.position + head.forward * 0.1f + Random.insideUnitSphere * 0.04f, 0.35f, oilColor);
                hit = true; where = "your lenses";
            }
            var hti = HandTouchInput.Instance;
            if (hti != null)
                foreach (bool left in new[] { true, false })
                    if (hti.TryGetPalm(left, out Pose palm) && Vector3.Distance(palm.position, pan) < spatterReachHand)
                    { hit = true; where = where == null ? (left ? "your left hand" : "your right hand") : where + " and hand"; break; }
            // a little oil always lands on the counter around the pan
            MessTracker.AddSpill(pan + new Vector3(Random.Range(-0.15f, 0.15f), -0.03f, Random.Range(-0.15f, 0.15f)), 1.5e-6f);
            if (!hit) return;
            MessTracker.AddSpatter();
            CookingAudio.Play(Sfx.Splash, pan, 0.5f);
            if (mm != null && mm.Hud != null) mm.Hud.Flash($"Ouch! Hot oil spattered onto {where} (mess penalty)", new Color(1f, 0.6f, 0.3f), 2.5f);
        }
    }

    // ---------------- Steam fogs the view a little; smoke from burning food is an early warning ----------------
    public class SteamSmokeSystem : MonoBehaviour
    {
        [Range(0, 1)] public float maxSteamFog = 0.3f, maxSmokeFog = 0.4f;
        public float fogReach = 0.55f;
        public float burnWarnAt = 0.15f;
        GameObject fogQuad; Renderer fogRend; MaterialPropertyBlock mpb;
        float fog, smokeFog, rescan;
        PotBoil[] pots = new PotBoil[0];
        readonly Dictionary<CookingItem, ParticleSystem> burnSmoke = new Dictionary<CookingItem, ParticleSystem>();
        readonly HashSet<CookingItem> warned = new HashSet<CookingItem>();
        readonly Dictionary<CookingItem, float> lastHeat = new Dictionary<CookingItem, float>();
        public static SteamSmokeSystem Instance { get; private set; }

        void Awake() { Instance = this; mpb = new MaterialPropertyBlock(); }
        public void ResetMission() { warned.Clear(); }

        // When the item was last on the heat (used to judge whether the dish is still hot)
        public float LastHeated(CookingItem it) => it != null && lastHeat.TryGetValue(it, out var t) ? t : -1f;

        void Update()
        {
            var head = RuntimeUI.Head();
            if (head == null) return;
            if (fogQuad == null)
            {
                fogQuad = RuntimeUI.Quad(head, "SteamFog", new Vector3(0, 0, 0.12f), new Vector2(0.5f, 0.36f), new Color(1, 1, 1, 0), 5);
                fogRend = fogQuad.GetComponentInChildren<Renderer>();
            }
            if (Time.time > rescan) { rescan = Time.time + 0.5f; pots = FindObjectsByType<PotBoil>(FindObjectsSortMode.None); }

            float steam = 0f, smoke = 0f;
            foreach (var p in pots)
            {
                if (p == null) continue;
                Vector3 d = head.position - p.transform.position;
                if (d.y < 0f) continue;
                float near = 1f - Mathf.Clamp01(d.magnitude / fogReach);
                float above = Mathf.Clamp01(1f - new Vector2(d.x, d.z).magnitude / 0.35f); // leaning over the pot
                steam = Mathf.Max(steam, p.Intensity * near * above);
                smoke = Mathf.Max(smoke, p.SmokeAmount * near);
            }

            var cm = CookingManager.Instance; var mm = MissionManager.Instance;
            if (cm != null)
                foreach (var it in cm.LiveItems)
                {
                    if (it == null) continue;
                    if (StoveBurner.TotalFluxAt(it.transform.position) > 0.02f) lastHeat[it] = Time.time;
                    float burn = Burn(it);
                    // Cooking smoke: light wisps when it's nicely done, then thicker and darker as it overcooks
                    bool cookSmoke = CookSmoke.Get(it, out float csAmt, out float csDark);
                    if (burn <= 0.01f && (!cookSmoke || csAmt <= 0.01f) && !burnSmoke.ContainsKey(it)) continue;
                    if (!burnSmoke.TryGetValue(it, out var ps) || ps == null)
                        burnSmoke[it] = ps = FxUtil.Emitter(it.transform, "BurnSmoke", new Color(0.35f, 0.35f, 0.38f, 0.55f), 0.07f, 0.1f, 2.5f, 0.05f);
                    float amt = Mathf.Max(burn, csAmt), dark = Mathf.Max(burn, csDark);
                    var psMain = ps.main;
                    psMain.startColor = CookSmoke.ColorFor(dark);
                    psMain.startSize = Mathf.Lerp(0.045f, 0.08f, dark);
                    FxUtil.Rate(ps, amt > 0.05f ? Mathf.Lerp(dark < 0.2f ? 4f : 6f, 35f, amt * (0.4f + 0.6f * dark)) : 0f);
                    float near = 1f - Mathf.Clamp01(Vector3.Distance(head.position, it.transform.position) / (fogReach * 1.3f));
                    smoke = Mathf.Max(smoke, burn * near);
                    if (burn > burnWarnAt && warned.Add(it) && mm != null && mm.InMission && mm.Hud != null)
                    {
                        mm.Hud.Flash($"Smoke! The {it.DisplayName} is starting to burn - take it off the heat!", new Color(1f, 0.5f, 0.3f), 4f);
                        CookingAudio.Play(Sfx.Burnt, it.transform.position, 0.6f);
                    }
                }

            float k = 1f - Mathf.Exp(-3f * Time.deltaTime);
            float fogOn = GameSettings.SteamFog ? 1f : 0f; // Settings > Steam & fog
            fog = Mathf.Lerp(fog, steam * maxSteamFog * fogOn, k);
            smokeFog = Mathf.Lerp(smokeFog, smoke * maxSmokeFog * fogOn, k);
            Color c = Color.Lerp(new Color(1f, 1f, 1f, 0f), new Color(0.45f, 0.45f, 0.47f, 0f), smokeFog / Mathf.Max(0.001f, fog + smokeFog));
            c.a = Mathf.Clamp01(fog + smokeFog);
            FxUtil.Tint(fogRend, c, mpb);
            fogQuad.SetActive(c.a > 0.005f);
        }

        static float Burn(CookingItem it)
        {
            float b = 0f;
            var fd = it.GetComponent<FoodDoneness>(); if (fd != null) b = Mathf.Max(fd.BurnBottom, fd.BurnTop);
            if (it.Fluid != null) b = Mathf.Max(b, it.Fluid.Burnt);
            if (it.Id.Contains("burnt")) b = 1f;
            return b;
        }
    }

    // ---------------- Plated dish grading + photo ----------------
    public class DishGrade
    {
        public bool found; public string dishName = "-";
        public int doneness, arrangement, hotness, total;
        public float servedTempC;
        public Texture2D photo;
    }

    public static class DishGrader
    {
        public static DishGrade Grade(MissionDefinition m, bool success)
        {
            var g = new DishGrade();
            var cm = CookingManager.Instance; if (cm == null) return g;
            string target = null;
            if (m != null && m.objectives != null)
                for (int i = m.objectives.Count - 1; i >= 0; i--) if (m.objectives[i].type == ObjectiveType.CreateItem) { target = m.objectives[i].target; break; }
            CookingItem dish = null;
            foreach (var it in cm.LiveItems) if (it != null && it.Id == target) dish = it;
            if (dish == null) foreach (var it in cm.LiveItems) if (it != null && it.Definition != null && it.Definition.shape == ItemShape.Plate && it.Definition.food != FoodLook.None) dish = it;
            if (dish == null) return g;
            g.found = true; g.dishName = dish.DisplayName;

            // How cooked: doneness close to 1 without burning
            float cooked = 1f, burn = 0f;
            var fd = dish.GetComponent<FoodDoneness>();
            if (fd != null) { cooked = fd.Cooked; burn = Mathf.Max(fd.BurnBottom, fd.BurnTop); }
            if (dish.Fluid != null) { cooked = Mathf.Min(cooked, Mathf.Max(dish.Fluid.Cooked, 0.0001f) > 0 ? dish.Fluid.Cooked : cooked); burn = Mathf.Max(burn, dish.Fluid.Burnt); }
            g.doneness = Mathf.RoundToInt(Mathf.Clamp01(cooked) * 100f * (1f - Mathf.Clamp01(burn)));

            // Arrangement: plate level, food centred, no clutter lying on the plate
            float upright = Mathf.Clamp01((Vector3.Dot(dish.transform.up, Vector3.up) - 0.85f) / 0.15f);
            float centred = 1f;
            if (dish.FoodRenderer != null)
            {
                Vector3 off = dish.FoodRenderer.bounds.center - dish.transform.position; off.y = 0;
                float r = (dish.Definition != null ? dish.Definition.size.x : 0.22f) * 0.5f;
                centred = 1f - Mathf.Clamp01(off.magnitude / Mathf.Max(0.01f, r * 0.6f));
            }
            int clutter = 0;
            foreach (var o in cm.LiveItems)
            {
                if (o == null || o == dish) continue;
                Vector3 d = o.transform.position - dish.transform.position;
                if (d.y > -0.01f && d.y < 0.08f && new Vector2(d.x, d.z).magnitude < 0.1f) clutter++;
            }
            g.arrangement = Mathf.RoundToInt(Mathf.Clamp01(0.45f * upright + 0.45f * centred + 0.1f - 0.2f * clutter) * 100f);

            // Hot when served: cools from ~80°C after it last left the heat
            float t0 = Mathf.Max(dish.SpawnTime, SteamSmokeSystem.Instance != null ? SteamSmokeSystem.Instance.LastHeated(dish) : -1f);
            g.servedTempC = 22f + 58f * Mathf.Exp(-(Time.time - t0) / 150f);
            g.hotness = Mathf.RoundToInt(Mathf.Clamp01((g.servedTempC - 35f) / 25f) * 100f);
            g.total = Mathf.RoundToInt((g.doneness + g.arrangement + g.hotness) / 3f);
            g.photo = Photo(dish);
            return g;
        }

        public static Texture2D Photo(CookingItem dish, int size = 256)
        {
            var head = RuntimeUI.Head();
            Vector3 p = dish.transform.position;
            Vector3 toHead = head != null ? head.position - p : Vector3.back; toHead.y = 0;
            toHead = toHead.sqrMagnitude > 1e-4f ? toHead.normalized : Vector3.back;
            var go = new GameObject("DishPhotoCam");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 40f; cam.nearClipPlane = 0.01f; cam.farClipPlane = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.98f, 0.93f, 0.84f);
            go.transform.position = p + toHead * 0.2f + Vector3.up * 0.32f;
            go.transform.LookAt(p);
            var rt = RenderTexture.GetTemporary(size, size, 24, RenderTextureFormat.ARGB32);
            Texture2D tex = null;
            try
            {
                cam.targetTexture = rt; cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0); tex.Apply();
                RenderTexture.active = prev;
            }
            catch (System.Exception e) { Debug.LogWarning("[CookingMR] Dish photo failed: " + e.Message); }
            finally { cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Object.Destroy(go); }
            return tex;
        }
    }
}
