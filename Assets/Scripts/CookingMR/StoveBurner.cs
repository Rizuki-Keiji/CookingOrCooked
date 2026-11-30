using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // A gas burner with a real ignition sequence and a real-time heat field.
    //  - Poke the KNOB: the igniter clicks (tick-tick-tick) and the gas lights with a whoosh. Poke again to turn it off.
    //  - LOW / MED / HIGH buttons set the flame. Higher flame = hotter pan = food cooks (and burns) faster.
    //  - The burner itself heats up and cools down gradually (glows red while hot).
    //  - HeatFluxAt(point) is the heat a pan bottom receives at that point: strongest above the flame ring,
    //    weaker in the middle, nothing off to the side. PanHeat uses it to build hot and cold zones on the pan.
    // Added automatically to the KitchenFixture with id "stove", or add it yourself to any burner object.
    [DisallowMultipleComponent]
    public class StoveBurner : MonoBehaviour
    {
        public static readonly List<StoveBurner> All = new List<StoveBurner>();
        public enum Level { Low = 1, Medium = 2, High = 3 }

        [Header("Igniter")]
        [Tooltip("Igniter clicks before the gas catches (random between min and max)")]
        public int minIgniterClicks = 1, maxIgniterClicks = 3;
        public float clickInterval = 0.22f;
        [Tooltip("Chance that a click fails to light (adds another click)")]
        [Range(0, 1)] public float misfireChance = 0.25f;
        [Tooltip("Turn the stove off automatically when a mission ends")]
        public bool turnOffWhenMissionEnds = true;
        [Tooltip("Lit on mission start (old behaviour). Off = the player must ignite it")]
        public bool startLit = false;

        [Header("Heat")]
        public Level level = Level.Medium;
        [Tooltip("Flame ring radius (m). Empty = 40% of the burner's width")]
        public float flameRadius = 0f;
        [Tooltip("Seconds for the burner to reach full output after lighting")]
        public float spoolUpSeconds = 1.5f;
        [Tooltip("Heat reaches this high above the burner top (m)")]
        public float heatReachHeight = 0.12f;
        [Tooltip("Output per level (0..1)")]
        public float lowOutput = 0.45f, mediumOutput = 0.65f, highOutput = 1f;

        [Header("Controls placement (local to the kitchen station, auto when zero)")]
        public Vector3 controlsOffset = Vector3.zero;
        public bool createControls = true;

        public bool IsLit { get; private set; }
        public bool IsIgniting { get; private set; }
        public float Output { get; private set; }  // 0..1, ramps
        public Vector3 Center => transform.position + Vector3.up * TopOffset;
        public float Radius => radius;

        float radius, TopOffset, nextClick; int clicksLeft;
        Renderer burnerRenderer; MaterialPropertyBlock mpb; Color coldColor;
        readonly List<Transform> flames = new List<Transform>();
        readonly List<Renderer> flameRends = new List<Renderer>();
        GameObject flameRoot, controls;
        TextMeshPro knobLabel; Transform knobPointer;
        readonly Dictionary<Level, TouchButton3D> levelButtons = new Dictionary<Level, TouchButton3D>();
        AudioSource gasLoop; static AudioClip s_Gas;
        bool wasInMission;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); if (gasLoop != null) gasLoop.Stop(); }

        void Start()
        {
            var mf = GetComponent<MeshFilter>();
            Bounds b = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, new Vector3(1, 0.02f, 1));
            radius = Mathf.Max(0.03f, b.extents.x * Mathf.Abs(transform.lossyScale.x));
            TopOffset = b.max.y * Mathf.Abs(transform.lossyScale.y);
            if (flameRadius <= 0) flameRadius = radius * 0.4f / 0.5f * 0.5f; // 40% of width
            burnerRenderer = GetComponent<Renderer>();
            mpb = new MaterialPropertyBlock();
            coldColor = new Color(0.16f, 0.16f, 0.18f);
            BuildFlames();
            if (createControls) BuildControls();
            if (startLit) { IsLit = true; Output = 1; }
            Refresh();
        }

        // ---------------- Controls ----------------
        public void PressKnob()
        {
            if (IsLit || IsIgniting) TurnOff();
            else Ignite();
        }

        public void Ignite()
        {
            if (IsLit || IsIgniting) return;
            IsIgniting = true;
            clicksLeft = Random.Range(Mathf.Max(1, minIgniterClicks), Mathf.Max(minIgniterClicks, maxIgniterClicks) + 1);
            nextClick = Time.time;
            Refresh();
        }

        public void TurnOff()
        {
            IsLit = false; IsIgniting = false;
            CookingAudio.Play(Sfx.KnobOff, Center, 0.7f);
            Refresh();
        }

        public void SetLevel(Level l) { level = l; CookingAudio.Play(Sfx.KnobOff, Center, 0.4f); Refresh(); }

        float TargetOutput => !IsLit ? 0f : level == Level.Low ? lowOutput : level == Level.High ? highOutput : mediumOutput;

        // ---------------- Heat field ----------------
        // Heat flux (0..1) reaching a horizontal surface at world point p (a pan bottom).
        public float HeatFluxAt(Vector3 p)
        {
            if (Output <= 0.001f) return 0f;
            Vector3 c = Center;
            float dy = p.y - c.y;
            if (dy < -0.03f || dy > heatReachHeight) return 0f;
            float vertical = 1f - Mathf.Clamp01((dy - 0.01f) / heatReachHeight);
            Vector3 d = p - c; d.y = 0;
            float r = d.magnitude;
            // Strongest right above the flame ring, still hot in the middle, fading out past the burner edge
            float ring = Mathf.Exp(-Mathf.Pow((r - flameRadius) / (radius * 0.45f), 2f));
            float inner = r < flameRadius ? 0.55f : 0f;
            float outer = 1f - Mathf.Clamp01((r - radius) / (radius * 0.8f));
            return Output * vertical * Mathf.Clamp01(Mathf.Max(ring, inner)) * outer;
        }

        public bool IsUnder(Vector3 p, float extra = 0.02f)
        {
            Vector3 d = p - Center; float dy = d.y; d.y = 0;
            return d.magnitude < radius + extra && dy > -0.05f && dy < heatReachHeight + 0.1f;
        }

        // The burner a pan/pot at p is actually sitting on: the one heating it most, or (when all are off) the one
        // whose centre is closest underneath. Null when it isn't over any burner.
        public static StoveBurner Under(Vector3 p, float extra = 0.03f)
        {
            StoveBurner best = null; float bestFlux = 0f, bestDist = float.MaxValue;
            foreach (var b in All)
            {
                if (b == null || !b.isActiveAndEnabled || !b.IsUnder(p, extra)) continue;
                float flux = Mathf.Max(b.HeatFluxAt(p), b.HeatFluxAt(p + Vector3.down * 0.03f));
                Vector3 d = p - b.Center; d.y = 0f;
                float dist = d.magnitude;
                if (flux > bestFlux + 0.01f || (Mathf.Abs(flux - bestFlux) <= 0.01f && dist < bestDist)) { best = b; bestFlux = flux; bestDist = dist; }
            }
            return best;
        }

        // Summed flux of every burner in the scene
        public static float TotalFluxAt(Vector3 p)
        {
            float f = 0; foreach (var b in All) if (b != null) f += b.HeatFluxAt(p);
            return Mathf.Min(1.2f, f);
        }

        void Update()
        {
            var mm = MissionManager.Instance;
            bool inMission = mm != null && mm.InMission;
            if (wasInMission && !inMission && turnOffWhenMissionEnds && (IsLit || IsIgniting)) { IsLit = false; IsIgniting = false; Refresh(); }
            if (!wasInMission && inMission && startLit && !IsLit) { IsLit = true; Refresh(); }
            wasInMission = inMission;

            if (IsIgniting && Time.time >= nextClick)
            {
                CookingAudio.Play(Sfx.Igniter, Center, 0.8f);
                SparkFlash();
                nextClick = Time.time + clickInterval;
                if (Random.value > misfireChance) clicksLeft--;
                if (clicksLeft <= 0)
                {
                    IsIgniting = false; IsLit = true;
                    CookingAudio.Play(Sfx.Ignite, Center, 0.9f);
                    Output = Mathf.Max(Output, 0.15f);
                    Refresh();
                }
            }

            float target = TargetOutput;
            float rate = 1f / Mathf.Max(0.05f, target > Output ? spoolUpSeconds : spoolUpSeconds * 0.5f);
            Output = Mathf.MoveTowards(Output, target, rate * Time.deltaTime);

            AnimateFlames();
            UpdateGlow();
            UpdateGas();
        }

        // ---------------- Visuals: real gas flame ----------------
        // A ring of flame tongues (CookingMR/Flame shader: blue inner cone, soft outer flame, flicker).
        // Every tongue sphere-casts upwards each frame: when something solid is above (a pan, a pot, a hand),
        // the tongue is cut off right under it and bends outwards along its bottom, the way a real flame
        // spreads under a pan, so it never pokes through. Squashed tongues get yellow-orange tips.
        [Header("Flame look")]
        [Tooltip("Number of flame jets around the ring")]
        public int flameJets = 24;
        [Tooltip("Free-standing flame height at LOW and HIGH (m)")]
        public float flameHeightLow = 0.012f, flameHeightHigh = 0.035f;
        [Tooltip("Flame width at the jet (m)")]
        public float flameWidth = 0.011f;
        [Tooltip("Gap kept between a squashed flame and the pan bottom (m)")]
        public float flameClearance = 0.0015f;
        [Tooltip("Layers that block the flame. Default = everything (triggers are always ignored)")]
        public LayerMask flameBlockers = ~0;

        static Mesh s_Tongue;
        static Material s_FlameMat;
        static readonly RaycastHit[] s_Hits = new RaycastHit[8];
        readonly List<Vector3> jetLocal = new List<Vector3>();   // jet positions in flameRoot space
        readonly List<float> jetSeed = new List<float>();
        MaterialPropertyBlock flameMpb;
        bool shaderFlame;

        // Two crossed quads, base at the origin, 1 m tall, 1 m wide (uv.y up the flame)
        static Mesh Tongue()
        {
            if (s_Tongue != null) return s_Tongue;
            var v = new[] {
                new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(-0.5f, 1, 0), new Vector3(0.5f, 1, 0),
                new Vector3(0, 0, -0.5f), new Vector3(0, 0, 0.5f), new Vector3(0, 1, -0.5f), new Vector3(0, 1, 0.5f) };
            var uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            var t = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
            s_Tongue = new Mesh { name = "FlameTongue" };
            s_Tongue.vertices = v; s_Tongue.uv = uv; s_Tongue.triangles = t;
            s_Tongue.RecalculateBounds();
            s_Tongue.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(1.5f, 1.5f, 1.5f)); // room for the bend
            return s_Tongue;
        }

        static Material FlameMaterial(out bool shader)
        {
            if (s_FlameMat == null)
            {
                var sh = Shader.Find("CookingMR/Flame");
                if (sh != null && sh.isSupported) s_FlameMat = new Material(sh) { name = "CookingFlame" };
                else Debug.LogWarning("[CookingMR] Shader 'CookingMR/Flame' not found or unsupported, the stove uses simple blue flames.");
            }
            shader = s_FlameMat != null;
            return s_FlameMat != null ? s_FlameMat : RuntimeUI.MakeMaterial(new Color(0.3f, 0.55f, 1f, 0.75f));
        }

        void BuildFlames()
        {
            // Sibling of the burner (the burner disc is scaled very flat, children would be squashed)
            flameRoot = new GameObject("Flames_" + name);
            flameRoot.transform.SetParent(transform.parent, false);
            flameMpb = new MaterialPropertyBlock();
            var mat = FlameMaterial(out shaderFlame);
            int n = Mathf.Clamp(flameJets, 6, 48);
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("Flame" + i);
                go.transform.SetParent(flameRoot.transform, false);
                float a = i * Mathf.PI * 2f / n;
                Vector3 world = Center + transform.rotation * new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * flameRadius;
                jetLocal.Add(flameRoot.transform.InverseTransformPoint(world));
                jetSeed.Add(Random.value * 10f);
                go.AddComponent<MeshFilter>().sharedMesh = Tongue();
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                flames.Add(go.transform); flameRends.Add(r);
            }
        }

        // Distance straight up from 'from' to the first solid thing that isn't the stove itself (or max)
        float ClearAbove(Vector3 from, Vector3 up, float radius, float max)
        {
            int n = Physics.SphereCastNonAlloc(from, radius, up, s_Hits, max, flameBlockers, QueryTriggerInteraction.Ignore);
            float best = max;
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.collider == null) continue;
                Transform ht = h.collider.transform;
                if (ht == transform || ht.IsChildOf(transform) || (flameRoot != null && ht.IsChildOf(flameRoot.transform))) continue;
                if (controls != null && ht.IsChildOf(controls.transform)) continue;
                if (h.distance <= 0f)
                {
                    // Already overlapping at the jet: a movable thing (pan sitting right on the burner, a hand) blocks it,
                    // static kitchen geometry around the burner doesn't
                    if (h.collider.attachedRigidbody != null) return 0f;
                    continue;
                }
                if (h.distance < best) best = h.distance;
            }
            return best;
        }

        void AnimateFlames()
        {
            bool show = Output > 0.02f || Time.time < sparkUntil;
            if (flameRoot.activeSelf != show) flameRoot.SetActive(show);
            if (!show) return;
            Transform fr = flameRoot.transform;
            float inv = 1f / Mathf.Max(1e-4f, Mathf.Abs(fr.lossyScale.x)); // flameRoot's parent may be scaled
            Vector3 up = transform.up;
            bool spark = Time.time < sparkUntil && !IsLit;
            float lvl = Mathf.InverseLerp(lowOutput, highOutput, Output);
            for (int i = 0; i < flames.Count; i++)
            {
                Vector3 baseW = fr.TransformPoint(jetLocal[i]);
                Vector3 outW = Vector3.ProjectOnPlane(baseW - Center, up);
                outW = outW.sqrMagnitude > 1e-8f ? outW.normalized : transform.right;
                float flicker = 0.85f + 0.3f * Mathf.PerlinNoise(Time.time * 6f, jetSeed[i]);
                float h = spark ? 0.008f : Mathf.Lerp(flameHeightLow, flameHeightHigh, lvl) * Mathf.Clamp01(Output / Mathf.Max(0.05f, lowOutput)) * flicker;
                float w = flameWidth * (0.8f + 0.4f * Output);

                // Something solid above? Cut the flame under it and lay it outwards
                float clear = ClearAbove(baseW + up * 0.001f, up, w * 0.3f, h + 0.01f) - flameClearance;
                float lean = 12f, len = h, squash = 0f;
                if (clear < h)
                {
                    float room = Mathf.Max(0.0015f, clear);
                    squash = 1f - room / h;
                    // Lean out until the tongue's height fits under the pan (max 78 degrees), then let it run along the bottom
                    float c = Mathf.Clamp(room / h, Mathf.Cos(78f * Mathf.Deg2Rad), 1f);
                    lean = Mathf.Max(lean, Mathf.Acos(c) * Mathf.Rad2Deg);
                    len = Mathf.Min(h * 1.25f, room / Mathf.Cos(lean * Mathf.Deg2Rad));
                    w *= 1f + 0.4f * squash; // spreads out a little
                }
                Vector3 axis = Vector3.Cross(up, outW);
                Quaternion rot = Quaternion.AngleAxis(lean, axis) * Quaternion.LookRotation(outW, up);
                flames[i].SetPositionAndRotation(baseW, rot);
                flames[i].localScale = new Vector3(w * inv, len * inv, w * inv);

                if (shaderFlame)
                {
                    flameRends[i].GetPropertyBlock(flameMpb);
                    flameMpb.SetFloat("_Yellow", Mathf.Clamp01(squash * 0.9f + Mathf.Max(0f, lvl - 0.6f)));
                    flameMpb.SetFloat("_Seed", jetSeed[i]);
                    flameMpb.SetFloat("_Intensity", spark ? 2.5f : 1.2f + 0.8f * Output);
                    flameRends[i].SetPropertyBlock(flameMpb);
                }
            }
        }

        float sparkUntil;
        void SparkFlash() { sparkUntil = Time.time + 0.06f; }

        void UpdateGlow()
        {
            if (burnerRenderer == null) return;
            float glow = Output;
            if (Time.time < sparkUntil) glow = Mathf.Max(glow, 0.5f);
            Color c = Color.Lerp(coldColor, new Color(0.95f, 0.25f, 0.1f), glow);
            burnerRenderer.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
            mpb.SetColor("_EmissionColor", new Color(1f, 0.25f, 0.05f) * glow * 1.5f);
            burnerRenderer.SetPropertyBlock(mpb);
        }

        void UpdateGas()
        {
            if (Output < 0.02f) { if (gasLoop != null && gasLoop.isPlaying) gasLoop.Stop(); return; }
            if (gasLoop == null)
            {
                gasLoop = gameObject.AddComponent<AudioSource>();
                gasLoop.loop = true; gasLoop.playOnAwake = false; gasLoop.spatialBlend = 1f; gasLoop.minDistance = 0.3f; gasLoop.maxDistance = 6f;
                gasLoop.clip = CookingAudio.Instance != null ? CookingAudio.Instance.GasClip() : null;
            }
            if (gasLoop.clip == null) return;
            gasLoop.volume = (CookingAudio.Instance != null ? CookingAudio.Instance.volume : 0.8f) * 0.25f * Output;
            if (!gasLoop.isPlaying) gasLoop.Play();
        }

        // Short position name shown on the controls and HUD timers ("Front L"), set by the kitchen layout
        public string PositionTag { get; private set; } = "";

        // Compact control plate on the counter strip in front of the cooktop:
        // knob (poke = ignite / off) on the left, LOW / MED / HIGH stacked on the right, status underneath.
        void BuildControls()
        {
            var kitchen = KitchenAnchor.Instance;
            Transform parent = kitchen != null && kitchen.station != null ? kitchen.station.transform : transform.parent;
            controls = new GameObject("StoveControls_" + name);
            controls.transform.SetParent(parent, false);
            Vector3 local;
            if (controlsOffset != Vector3.zero) local = controlsOffset;
            else if (kitchen != null && kitchen.TryGetBurnerControls(transform, out var aLocal, out var posTag))
            {
                PositionTag = posTag;
                local = parent.InverseTransformPoint(kitchen.transform.TransformPoint(aLocal));
            }
            else { local = parent.InverseTransformPoint(Center) + new Vector3(0, 0.02f, -radius - 0.09f); local.y = 0.02f; }
            controls.transform.localPosition = local;
            controls.transform.localRotation = Quaternion.Euler(55f, 0f, 0f); // lying back like the Recenter button

            // Backing plate so each burner's controls read as one unit
            RuntimeUI.Quad(controls.transform, "Plate", new Vector3(0, -0.004f, 0.004f), new Vector2(0.118f, 0.084f), new Color(0.1f, 0.1f, 0.12f, 0.9f), 18);
            var tagText = RuntimeUI.Text(controls.transform, "Tag", new Vector3(0, 0.03f, 0), new Vector2(0.11f, 0.014f), 5.5f, TextAlignmentOptions.Center, 21);
            tagText.text = string.IsNullOrEmpty(PositionTag) ? "<b>BURNER</b>" : "<b>" + PositionTag.ToUpper() + "</b>";
            tagText.color = new Color(1f, 0.75f, 0.35f);

            // Knob: round dial with a pointer
            var knobBtn = RuntimeUI.Button(controls.transform, "", new Vector3(-0.028f, 0.0f, 0), new Vector2(0.046f, 0.046f), new Color(0.2f, 0.2f, 0.22f, 0.95f), PressKnob, 8, 20);
            knobBtn.name = "Btn_Knob";
            var dial = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyImmediate(dial.GetComponent<Collider>());
            dial.name = "Dial"; dial.transform.SetParent(knobBtn.transform, false);
            dial.transform.localRotation = Quaternion.Euler(90, 0, 0);
            dial.transform.localScale = new Vector3(0.036f, 0.008f, 0.036f);
            dial.transform.localPosition = new Vector3(0, 0, -0.008f);
            dial.GetComponent<Renderer>().sharedMaterial = RuntimeUI.MakeMaterial(new Color(0.75f, 0.75f, 0.78f));
            var ptr = RuntimeUI.Quad(knobBtn.transform, "Pointer", new Vector3(0, 0, -0.0171f), new Vector2(0.005f, 0.016f), new Color(0.9f, 0.2f, 0.15f), 22);
            var pivot = new GameObject("PointerPivot").transform; pivot.SetParent(knobBtn.transform, false);
            ptr.transform.SetParent(pivot, false); ptr.transform.localPosition = new Vector3(0, 0.009f, -0.0171f);
            knobPointer = pivot;
            knobLabel = RuntimeUI.Text(controls.transform, "KnobLabel", new Vector3(0, -0.035f, 0), new Vector2(0.112f, 0.014f), 5f, TextAlignmentOptions.Center, 21);

            float y = 0.019f;
            foreach (Level l in new[] { Level.High, Level.Medium, Level.Low })
            {
                var lv = l;
                var b = RuntimeUI.Button(controls.transform, l == Level.Medium ? "MED" : l.ToString().ToUpper(), new Vector3(0.03f, y, 0), new Vector2(0.044f, 0.0175f), RuntimeUI.NeutralColor, () => SetLevel(lv), 5.5f, 20);
                levelButtons[l] = b;
                y -= 0.0195f;
            }
        }

        void Refresh()
        {
            if (knobLabel != null) knobLabel.text = IsIgniting ? "<color=#FFD050>IGNITING...</color>" : IsLit ? "<color=#60A0FF>ON</color> - poke knob = off" : "OFF - poke knob = ignite";
            if (knobPointer != null) knobPointer.localRotation = Quaternion.Euler(0, 0, IsLit ? -90f - 30f * ((int)level - 1) : 0f);
            foreach (var kv in levelButtons)
                if (kv.Value != null && kv.Value.Label != null)
                    kv.Value.Label.color = kv.Key == level ? new Color(1f, 0.75f, 0.25f) : Color.white;
        }

        void OnDestroy() { if (controls != null) Destroy(controls); if (flameRoot != null) Destroy(flameRoot); }
    }
}
