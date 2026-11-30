using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Liquid inside a container item.
    //  - Inside the container it is drawn as ONE seamless liquid volume (side + level surface that stays horizontal,
    //    sloshes when you move and shrinks as liquid pours out). The droplets underneath are invisible physics.
    //  - Only liquid that leaves the container (pouring, spilling) is drawn as drops, stretched along their motion so a pour reads as a stream.
    //  - Leak guard: a droplet can only leave through the opening. If one slips through a wall or the floor (fast hand
    //    movement, thin colliders) it is put back inside; big hand-tracking jumps carry the liquid along with the container.
    // Made of small physics droplets.
    //  - Droplets collide with everything (pan, counter, other droplets).
    //  - Cohesion pulls them together (egg stays a blob), viscosity slows them (water splashes, egg oozes).
    //  - While the container is upright, droplets are kept inside even if the hand moves fast
    //    (hand tracking can teleport the container). Tip it past 'spillAngle' and it pours out for real.
    public class FluidBody : MonoBehaviour
    {
        public float spillAngle = 55f;
        public float spilledLifetime = 4f;
        [Header("Puddles")]
        [Tooltip("Droplets that come to rest merge into one smooth puddle (inside the container and on surfaces when spilled)")]
        public bool mergeIntoPuddles = true;
        [Tooltip("Speed (m/s, relative to the container) below which a droplet counts as settled")]
        public float settleSpeed = 0.05f;
        public float settleTime = 0.35f;
        [Tooltip("Container acceleration (m/s²) that splashes a puddle back into droplets")]
        public float shakeToBreak = 9f;
        [Tooltip("Spilled puddles on the counter fade out after this long")]
        public float spilledPuddleLifetime = 10f;
        [Header("Seamless liquid")]
        [Tooltip("Draw the liquid inside the container as one smooth volume instead of many balls")]
        public bool volumeMesh = true;
        [Tooltip("How much the surface tilts when the container accelerates")]
        public float sloshAmount = 0.012f;
        [Tooltip("Container moves more than this in one physics step (m) = carry the liquid with it (stops leaks on hand-tracking jumps)")]
        public float carryDistance = 0.012f;
        public float carryAngle = 8f;

        class Drop { public Rigidbody rb; public Transform vis; public Renderer r; public bool spilled, yolk; public float spilledAt; public float radius; public bool inside = true; public Vector3 lastLocal; public float still; public Puddle merged; public float heatK = 1f; }
        class Puddle
        {
            public GameObject go; public Renderer r; public MeshCollider col; public readonly List<Drop> members = new List<Drop>();
            public bool inContainer; public float volume, radius, thickness, lastAdded; public Transform parent;
            // water-like surface: its own mesh that ripples where it's touched
            public Mesh mesh; public Vector3[] baseV, workV; public float agitation, lastRipple, lastSound, lastSplash;
            public readonly List<Vector4> ripples = new List<Vector4>(); // x,z (unit puddle space), start time, strength
        }
        readonly List<Puddle> puddles = new List<Puddle>();
        Puddle containerPuddle;
        Vector3 prevVel; float containerAcc;
        PanHeat heat;

        readonly List<Drop> drops = new List<Drop>();
        CookingItem owner;
        ContainerShape shape;
        FluidSettings s;
        Color baseColor, yolkColor, tint;
        float tintAmount;
        Vector3 lastPos, containerVel;
        bool reported;
        float lastImpactSound;
        MaterialPropertyBlock mpb;
        static Mesh s_Sphere;
        static PhysicsMaterial s_Mat;
        public System.Action<FluidBody> onMostlySpilled;
        public bool Pouring { get; set; }
        public CookingItem Owner => owner;

        // Every live liquid (hands touch them, see HandFluidInteraction)
        public static readonly List<FluidBody> All = new List<FluidBody>();

        // Spilled puddles still lying on the table/floor right now (used as a mess penalty at mission end)
        public static int CountSpilledPuddles()
        {
            int n = 0;
            foreach (var f in All)
            {
                if (f == null) continue;
                foreach (var p in f.puddles) if (!p.inContainer && p.go != null && p.volume > 1e-7f) n++;
            }
            return n;
        }
        // Mop / sponge: soaks up spilled puddles near 'p' (on the table or floor). Returns the volume removed (m³).
        public static float WipeSpilledNear(Vector3 p, float radius, float maxVolume)
        {
            float wiped = 0f;
            foreach (var f in new List<FluidBody>(All))
            {
                if (f == null) continue;
                for (int i = f.puddles.Count - 1; i >= 0; i--)
                {
                    var pd = f.puddles[i];
                    if (pd.inContainer || pd.go == null || pd.volume <= 1e-7f) continue;
                    Vector3 d = pd.go.transform.position - p;
                    if (Mathf.Abs(d.y) > 0.07f) continue;
                    d.y = 0f;
                    if (d.magnitude > radius + pd.radius) continue;
                    float take = Mathf.Min(pd.volume, maxVolume - wiped);
                    if (take <= 0f) return wiped;
                    float before = pd.volume;
                    pd.volume -= take; wiped += take;
                    if (pd.volume <= before * 0.08f || pd.volume <= 2e-7f) f.RemovePuddle(pd, true);
                    else
                    {
                        float k = Mathf.Sqrt(pd.volume / before);
                        var s = pd.go.transform.localScale;
                        pd.go.transform.localScale = new Vector3(s.x * k, s.y, s.z * k);
                        pd.radius *= k;
                    }
                }
            }
            return wiped;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        // ---------------- Visible doneness ----------------
        // cooked 0..1: raw egg white (glossy, greyish-clear) -> set (opaque matte white); yolk firms up.
        // burnt 0..1: browns, then blackens. Droplets over hotter zones get there first (heatK).
        public float Cooked { get; private set; }
        public float Burnt { get; private set; }
        bool hasDoneness;
        static readonly Color SetWhite = new Color(0.98f, 0.97f, 0.93f), SetYolk = new Color(1f, 0.78f, 0.28f);
        static readonly Color Brown = new Color(0.55f, 0.32f, 0.12f), Char = new Color(0.1f, 0.07f, 0.05f);
        public void SetDoneness(float cooked, float burnt)
        {
            cooked = Mathf.Clamp01(cooked); burnt = Mathf.Clamp01(burnt);
            if (hasDoneness && Mathf.Abs(cooked - Cooked) < 0.004f && Mathf.Abs(burnt - Burnt) < 0.004f) return;
            hasDoneness = true; Cooked = cooked; Burnt = burnt; ApplyColors();
        }
        static Color BurnColor(Color c, float b) => b < 0.6f ? Color.Lerp(c, Brown, b / 0.6f) : Color.Lerp(Brown, Char, (b - 0.6f) / 0.4f);
        Color DoneColor(Color raw, Color set, float k)
        {
            float ck = Mathf.Clamp01(Cooked * k), bk = Mathf.Clamp01(Burnt * Mathf.Lerp(0.6f, 1.4f, Mathf.InverseLerp(0.4f, 1.5f, k)));
            return BurnColor(Color.Lerp(raw, set, Mathf.SmoothStep(0f, 1f, ck)), bk);
        }
        float DoneSmooth(float k) => Mathf.Lerp(Mathf.Lerp(0.92f, 0.35f, Cooked * k), 0.12f, Burnt);

        // ---------------- Hands in the liquid ----------------
        float lastHandSound, lastHandSplash;
        // A hand point (fingertip/palm) at 'p' moving with 'vel'. Pushes the surface (it piles up in front of the hand),
        // shoves droplets, smears spilled puddles and can splash liquid out (which can land on your face).
        public bool HandTouch(Vector3 p, Vector3 vel, float radius)
        {
            if (owner == null) return false;
            var T = owner.transform;
            bool touched = false;
            Vector3 rel = vel - containerVel;
            if (IsContinuous && Volume > 1e-7f)
            {
                Vector3 lp = T.InverseTransformPoint(p);
                float level = shape.floorY + LevelFor(Volume);
                float radial = new Vector2(lp.x, lp.z).magnitude;
                if (lp.y < level + radius && lp.y > shape.floorY - radius && radial < shape.RadiusAt(Mathf.Clamp(lp.y, shape.floorY, shape.rimY)) + radius)
                {
                    touched = true;
                    Vector3 h = Vector3.ProjectOnPlane(rel, Vector3.up);
                    float depth = Mathf.Clamp01((level - lp.y) / 0.03f + 0.3f);
                    wobVel += Vector3.ClampMagnitude(-h * 30f * depth * Time.deltaTime, 0.6f);
                    splash = Mathf.Min(1.5f, splash + h.magnitude * 2f * Time.deltaTime + 0.02f);
                    if (h.magnitude > 0.25f && Time.time - lastHandSound > 0.45f)
                    {
                        lastHandSound = Time.time;
                        CookingAudio.Play(Sfx.Slosh, p, Mathf.Clamp01(h.magnitude / 1.5f) * 0.5f);
                    }
                    // A fast slap or flick near the surface throws liquid out
                    float sp = rel.magnitude;
                    if (sp > 1.1f && level - lp.y < 0.03f && Time.time - lastHandSplash > 0.15f)
                    {
                        lastHandSplash = Time.time;
                        float dV = Mathf.Min(Volume * 0.04f, 1.5e-5f * sp);
                        Volume -= dV; spilledVolume += Pouring ? 0f : dV;
                        MessTracker.AddSplash();
                        Vector3 surf = T.TransformPoint(new Vector3(lp.x, level, lp.z));
                        Vector3 outV = rel.y < -0.6f ? Vector3.up * sp * 0.8f + h * 0.4f : rel * 0.9f + Vector3.up * 0.6f;
                        LiquidSplash.Spawn(surf, outV, LiquidColor, Mathf.Clamp(Mathf.RoundToInt(sp * 5f), 4, 14), 0.5f);
                        NotifyLevel(false);
                    }
                    if (liquidR != null && Time.frameCount % 4 == 0) ApplyColors();
                }
            }
            // Droplets (raw egg): the hand pushes and drags them
            foreach (var d in drops)
            {
                if (d.rb == null || d.rb.isKinematic) continue;
                Vector3 dd = d.rb.position - p;
                float reach = radius + d.radius * 1.5f;
                if (dd.sqrMagnitude > reach * reach) continue;
                touched = true;
                if (d.merged != null && d.merged.inContainer) { BreakPuddle(d.merged); }
                if (d.merged != null) continue;
                Vector3 push = dd.sqrMagnitude > 1e-8f ? dd.normalized * 3f : Vector3.zero;
                d.rb.AddForce((vel - d.rb.linearVelocity) * 25f + push, ForceMode.Acceleration);
            }
            // Spilled puddles behave like the water in a container: touching ripples them, sweeping smears/spreads them,
            // a slap or flick splashes liquid off (which can reach your face)
            Vector3 hv = Vector3.ProjectOnPlane(vel, Vector3.up);
            for (int pi = puddles.Count - 1; pi >= 0; pi--)
            {
                var pd = puddles[pi];
                if (pd.inContainer || pd.go == null) continue;
                Vector3 lp = pd.go.transform.InverseTransformPoint(p);           // unit puddle space (radius 1, height 1)
                Vector3 ls = pd.go.transform.lossyScale;
                float hUp = lp.y * Mathf.Abs(ls.y);                               // metres above the puddle's base
                float rad = new Vector2(lp.x, lp.z).magnitude;
                if (hUp > pd.thickness + radius + 0.004f || hUp < -radius - 0.01f || rad > 1f + radius / Mathf.Max(1e-4f, pd.radius)) continue;
                touched = true;
                float sp = vel.magnitude;
                if (Time.time - pd.lastRipple > 0.06f || sp > 0.3f)
                {
                    pd.lastRipple = Time.time;
                    AddPuddleRipple(pd, new Vector2(lp.x, lp.z), Mathf.Clamp(0.15f + sp * 0.8f, 0.15f, 1f));
                }
                pd.agitation = Mathf.Min(2f, pd.agitation + (0.05f + hv.magnitude * 1.5f) * Time.deltaTime * 10f);
                if (sp > 0.2f && Time.time - pd.lastSound > 0.4f)
                {
                    pd.lastSound = Time.time;
                    CookingAudio.Play(Sfx.Slosh, p, Mathf.Clamp01(sp / 1.5f) * 0.35f);
                }
                if (hv.magnitude > 0.12f)
                {
                    // smear: the puddle follows the hand a bit and spreads thinner along the sweep
                    pd.go.transform.position += hv * Time.deltaTime * 0.5f;
                    pd.thickness = Mathf.Max(MinThickness * 0.45f, pd.thickness * (1f - Time.deltaTime * 0.6f));
                    SetPuddleSize(pd, Mathf.Min(0.35f, Mathf.Sqrt(pd.volume / (Mathf.PI * pd.thickness))));
                    pd.lastAdded = Mathf.Max(pd.lastAdded, Time.time - spilledPuddleLifetime * 0.5f);
                }
                // slap down into it or flick across it fast = a splash
                bool slap = vel.y < -0.7f && hUp < pd.thickness + 0.01f;
                bool flick = hv.magnitude > 1.1f;
                if ((slap || flick) && Time.time - pd.lastSplash > 0.15f && pd.volume > 1e-7f)
                {
                    pd.lastSplash = Time.time;
                    float dV = Mathf.Min(pd.volume * 0.15f, 1.2e-5f * sp);
                    pd.volume -= dV;
                    MessTracker.AddSplash();
                    Vector3 surf = pd.go.transform.TransformPoint(new Vector3(lp.x, 1f, lp.z));
                    Vector3 outV = slap ? Vector3.up * sp * 0.7f + Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up) * 0.4f : hv * 0.9f + Vector3.up * 0.5f;
                    LiquidSplash.Spawn(surf, outV, LiquidColor, Mathf.Clamp(Mathf.RoundToInt(sp * 5f), 3, 12), 0.5f);
                    CookingAudio.Play(Sfx.Slosh, p, Mathf.Clamp01(sp / 1.2f) * 0.6f);
                    if (pd.volume < 2e-7f) { RemovePuddle(pd, true); continue; }
                    SetPuddleSize(pd, Mathf.Min(0.35f, Mathf.Sqrt(pd.volume / (Mathf.PI * pd.thickness))));
                }
            }
            return touched;
        }

        // ---------------- Continuous liquid (water, oil, beaten egg) ----------------
        // The liquid is a VOLUME (m³), not balls. Tip the container and it pours over the lowest point of the rim
        // (weir flow: faster the deeper the lip is under the surface), as one continuous stream that lands where
        // physics says. Landing inside another container fills it; landing on the counter makes a puddle.
        // Raw egg (sticky, with a yolk) still uses droplets.
        public bool IsContinuous { get; private set; }
        public float Volume { get; private set; }
        public float Capacity { get; private set; }
        public float FlowRate { get; private set; }
        public float FillFraction => Capacity > 0f ? Volume / Capacity : 0f;
        public FluidPreset Preset => s != null ? s.preset : FluidPreset.None;
        public FluidSettings Settings => s;
        public Color LiquidColor => Cloudy(Color.Lerp(baseColor, tint, tintAmount));

        // Rice-washing starch: 0 = clear, 1 = milky. Swirling rice raises it, clean water poured in dilutes it
        // (so rinsing again really clears the water). Travels with the stream into whatever it is poured into.
        public float Cloudiness => cloud;
        float cloud;
        public static readonly Color StarchColor = new Color(0.93f, 0.93f, 0.88f);
        Color Cloudy(Color c) => cloud <= 0f ? c : Color.Lerp(c, StarchColor, cloud * 0.85f);
        public void SetCloudiness(float k) { cloud = Mathf.Clamp01(k); ApplyColors(); }
        public CookingItem LandingOn => stream != null && stream.Flowing ? stream.LandingItem : null;
        public float PouredOut { get; private set; }
        float initialVolume, spilledVolume, lastRuleCheck, addedMass;
        LiquidStream stream;
        readonly Dictionary<CookingItem, float> pouredInto = new Dictionary<CookingItem, float>();
        public float PouredInto(CookingItem target) => target != null && pouredInto.TryGetValue(target, out var v) ? v : 0f;
        public float InitialVolume => initialVolume;

        public void SetEmptyContainer(string id) { if (s != null) s.emptyContainerId = id; }
        public void ResetSpill() { reported = false; spilledVolume = 0f; pouredInto.Clear(); initialVolume = Mathf.Max(Volume, initialVolume); }

        // Volume of liquid up to height h above the floor (frustum: the wall radius changes linearly with height)
        float VolumeAt(float h)
        {
            float R0 = shape.floorRadius, k = (shape.rimRadius - shape.floorRadius) / Mathf.Max(1e-4f, shape.rimY - shape.floorY);
            h = Mathf.Max(0f, h);
            return Mathf.PI * (R0 * R0 * h + R0 * k * h * h + k * k * h * h * h / 3f);
        }

        float LevelFor(float vol)
        {
            float depth = Mathf.Max(0.002f, shape.rimY - shape.floorY);
            if (vol >= Capacity) return depth + (vol - Capacity) / Mathf.Max(1e-6f, Mathf.PI * shape.rimRadius * shape.rimRadius);
            float lo = 0f, hi = depth;
            for (int i = 0; i < 18; i++) { float m = (lo + hi) * 0.5f; if (VolumeAt(m) < vol) lo = m; else hi = m; }
            return (lo + hi) * 0.5f;
        }

        // Liquid arriving from a stream (cup, pot, the sink tap)
        public void AddVolume(float dV, Color c) => AddVolume(dV, c, 0f);
        public void AddVolume(float dV, Color c, float incomingCloud)
        {
            if (!IsContinuous || dV <= 0f) return;
            float mix = dV / Mathf.Max(1e-9f, Volume + dV);
            if (Volume < Capacity * 0.01f) { baseColor = c; cloud = incomingCloud; }
            else { baseColor = Color.Lerp(baseColor, c, mix); cloud = Mathf.Lerp(cloud, incomingCloud, mix); }
            Volume += dV;
            if (Volume > initialVolume) initialVolume = Volume;
            splash = Mathf.Min(1.2f, splash + 0.25f); // incoming stream stirs the surface
            ApplyColors();
            NotifyLevel(true);
        }

        void NotifyLevel(bool force)
        {
            if (!force && Time.time - lastRuleCheck < 0.15f) return;
            lastRuleCheck = Time.time;
            if (CookingManager.Instance != null && owner != null) CookingManager.Instance.OnLiquidChanged(owner, this);
        }

        // Pour 'dV' of liquid into 'target' (adds an empty liquid volume to an empty container first)
        public static bool Deliver(CookingItem target, float dV, FluidSettings settings, Color c, float cloud = 0f)
        {
            if (target == null || CookingManager.Instance == null) return false;
            var f = target.Fluid;
            if (f == null) f = CookingManager.Instance.AddEmptyLiquid(target, settings);
            if (f == null) return false;
            if (f.IsContinuous) f.AddVolume(dV, c, cloud); // a sticky droplet liquid (raw egg) just takes it in
            return true;
        }

        void ContinuousStep(Transform T, float dt)
        {
            FlowRate = 0f;
            if (Volume > 1e-7f)
            {
                Vector3 n = T.InverseTransformDirection((Vector3.up + wob).normalized);
                float ny = Mathf.Max(n.y, 0.05f);
                Vector2 hz = new Vector2(n.x, n.z);
                float slope = hz.magnitude / ny;
                float R = shape.rimRadius;
                float level = shape.floorY + LevelFor(Volume);
                float over = level + slope * R - shape.rimY;      // how far the surface is above the lowest point of the rim
                if (n.y < 0.05f) over = Mathf.Max(over, 0.03f); // upside down: everything comes out
                if (over > 0f)
                {
                    float w;
                    if (slope < 0.05f) w = 2f * Mathf.PI * R; // overfilled and level: it runs over all round
                    else { float d = Mathf.Min(over / slope, 2f * R); w = 2f * Mathf.Sqrt(Mathf.Max(0f, d * (2f * R - d))); }
                    w = Mathf.Clamp(w, 0.004f, 2f * Mathf.PI * R);
                    float visc = Mathf.Lerp(1f, 0.3f, s.viscosity);
                    FlowRate = Mathf.Min(0.6f * w * 4.43f * Mathf.Pow(over, 1.5f) * visc, Volume / dt); // weir equation
                }
                if (FlowRate > 0f)
                {
                    Vector2 dir2 = hz.sqrMagnitude > 1e-6f ? -hz.normalized : new Vector2(0f, 1f);
                    Vector3 lipW = T.TransformPoint(new Vector3(dir2.x * (R + 0.003f), shape.rimY, dir2.y * (R + 0.003f)));
                    Vector3 outW = Vector3.ProjectOnPlane(T.TransformDirection(new Vector3(dir2.x, 0f, dir2.y)), Vector3.up);
                    outW = outW.sqrMagnitude > 1e-6f ? outW.normalized : Vector3.zero;
                    Vector3 v0 = Vector3.ClampMagnitude(containerVel, 2f) * 0.8f + outW * Mathf.Sqrt(2f * 9.81f * Mathf.Max(over, 0.001f)) * 0.75f;
                    float dV = FlowRate * dt;
                    Volume -= dV; PouredOut += dV;
                    if (stream == null) stream = LiquidStream.Create("PourStream", liquidMat);
                    stream.absorb = Absorb;
                    var land = stream.Emit(lipW, v0, FlowRate, LiquidColor, owner, out var hitItem, out var hit, FillOf);
                    switch (land)
                    {
                        case LiquidStream.Landing.Container:
                            Deliver(hitItem, dV, s, LiquidColor, cloud);
                            pouredInto[hitItem] = PouredInto(hitItem) + dV;
                            break;
                        case LiquidStream.Landing.Drain: if (hitItem != null) pouredInto[hitItem] = PouredInto(hitItem) + dV; break;
                        case LiquidStream.Landing.Surface:
                            if (!Pouring) spilledVolume += dV;
                            MessTracker.AddSpill(hit.point, dV);
                            AddSpillVolume(hit.point, hit.normal, hit.collider.attachedRigidbody != null ? hit.collider.attachedRigidbody.transform : null, dV);
                            break;
                        default: if (!Pouring) spilledVolume += dV; MessTracker.AddLostLiquid(dV); break;
                    }
                }
            }
            if (heat != null && s.preset == FluidPreset.Water) heat.HasWater = Volume > Capacity * 0.05f;
            // The liquid's weight (1 L = 1 kg) is part of the container's mass
            if (ownerRb != null)
            {
                float want = Volume * 1000f * Mathf.Lerp(1f, 0.92f, s.preset == FluidPreset.Oil ? 1f : 0f);
                if (Mathf.Abs(want - addedMass) > 0.005f) { ownerRb.mass = Mathf.Max(0.01f, ownerRb.mass + want - addedMass); addedMass = want; }
            }
            NotifyLevel(false);
            if (!reported && !Pouring && !string.IsNullOrEmpty(s.emptyContainerId) && spilledVolume >= Mathf.Max(initialVolume, Capacity * 0.3f) * s.spillFraction)
            {
                reported = true;
                onMostlySpilled?.Invoke(this);
            }
        }

        static float FillOf(CookingItem it) => it != null && it.Fluid != null ? it.Fluid.FillFraction : 0f;

        // Liquid that landed on the counter / a board: grows one flat puddle there
        void AddSpillVolume(Vector3 point, Vector3 normal, Transform parent, float dV)
        {
            if (!mergeIntoPuddles || Vector3.Dot(normal, Vector3.up) < 0.6f) return;
            if (parent == null && KitchenAnchor.Instance != null) parent = KitchenAnchor.Instance.transform;
            Puddle target = null;
            foreach (var p in puddles)
            {
                if (p.inContainer || p.go == null || p.parent != parent) continue;
                Vector3 dd = p.go.transform.position - point;
                if (Mathf.Abs(dd.y) < 0.015f && new Vector2(dd.x, dd.z).magnitude < p.radius + 0.03f) { target = p; break; }
            }
            if (target == null)
            {
                target = NewPuddle(parent, false);
                target.go.transform.position = point + Vector3.up * 0.0005f;
                target.go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
                ApplyColors();
            }
            target.volume += dV; target.lastAdded = Time.time;
            target.thickness = MinThickness * 0.8f;
            SetPuddleSize(target, Mathf.Min(0.3f, Mathf.Sqrt(target.volume / (Mathf.PI * target.thickness))));
        }

        public float SpilledFraction
        {
            get { if (IsContinuous) return spilledVolume / Mathf.Max(1e-6f, Mathf.Max(initialVolume, Capacity * 0.3f)); if (drops.Count == 0) return 0; int n = 0; foreach (var d in drops) if (d.spilled) n++; return n / (float)drops.Count; }
        }

        Material mat;       // opaque Lit (raw-egg droplets)
        Material liquidMat; // transparent liquid shader (volume, puddles, pour stream)
        public bool HasPuddle => containerPuddle != null;

        // Liquid shader: how quickly each liquid turns opaque with depth (per cm). Water stays clear, egg is nearly solid.
        public static float AbsorbFor(FluidPreset p)
        {
            switch (p)
            {
                case FluidPreset.Water: return 0.06f;
                case FluidPreset.Oil: return 0.3f;
                case FluidPreset.BeatenEgg: return 2.5f;
                case FluidPreset.RawEgg: return 1.2f;
                default: return 0.6f;
            }
        }
        float Absorb => Mathf.Max(s == null ? 0.6f : Mathf.Lerp(AbsorbFor(s.preset), Mathf.Max(AbsorbFor(s.preset), 1.2f), tintAmount), CloudAbsorb); // cloudy / cooked = more opaque
        float CloudAbsorb => cloud <= 0f ? 0f : Mathf.Lerp(0.15f, 1.6f, cloud); // starchy water: milky, you can't see the rice
        float agitation, splash, boil, sentAgitation = -1f, sentBoil = -1f;

        // Seamless liquid volume
        GameObject liquidGo; Mesh liquidMesh; Renderer liquidR;
        Vector3[] lv; Vector3[] ln; int[] lt;
        const int Seg = 32;
        float baseFill; int initialCount;
        Vector3 wob, wobVel; Quaternion prevRot;
        float lastSlosh, insideFrac = 1f;
        bool volumeShown;
        Rigidbody ownerRb;

        public void Fill(CookingItem item, ContainerShape cs, FluidSettings settings, Material baseMat, float startFill = -1f)
        {
            owner = item; shape = cs; s = settings.Resolved(); mat = baseMat;
            liquidMat = CookingManager.Instance != null ? CookingManager.Instance.LiquidSurfaceMaterial : null;
            if (liquidMat == null) liquidMat = baseMat;
            heat = item.GetComponent<PanHeat>();
            if (heat != null && settings.preset == FluidPreset.Water) heat.HasWater = true;
            if (!cs.isContainer) shape = new ContainerShape { isContainer = true, floorY = 0, rimY = 0.05f, floorRadius = 0.03f, rimRadius = 0.03f };
            baseColor = s.color; yolkColor = s.yolkColor;
            mpb = new MaterialPropertyBlock();
            if (s_Sphere == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_Sphere = tmp.GetComponent<MeshFilter>().sharedMesh; Destroy(tmp);
            }
            IsContinuous = !s.yolk && s.cohesion < 0.6f;
            if (IsContinuous)
            {
                Capacity = VolumeAt(shape.rimY - shape.floorY);
                Volume = initialVolume = Capacity * Mathf.Clamp01(startFill >= 0f ? startFill : s.startFill);
                lastPos = owner.transform.position; prevRot = owner.transform.rotation;
                ownerRb = owner.GetComponent<Rigidbody>();
                if (heat != null) heat.HasWater = s.preset == FluidPreset.Water && Volume > Capacity * 0.05f;
                if (s_Mat == null) s_Mat = new PhysicsMaterial("Fluid") { dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
                volumeMesh = true;
                BuildLiquid();
                ApplyColors();
                return;
            }
            if (s_Mat == null) s_Mat = new PhysicsMaterial("Fluid") { dynamicFriction = 0.05f, staticFriction = 0.05f, bounciness = 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };

            var T = owner.transform;
            float pr = Mathf.Max(0.003f, s.dropletRadius);
            int n = Mathf.Clamp(s.droplets, 4, 60);
            float r0 = Mathf.Max(0.005f, shape.floorRadius * 0.75f - pr);
            for (int i = 0; i < n + (s.yolk ? 1 : 0); i++)
            {
                bool yolk = s.yolk && i == n;
                float rad = yolk ? pr * 2.2f : pr;
                float ang = i * 2.4f, dist = yolk ? 0f : r0 * Mathf.Sqrt((i + 0.5f) / n); // spiral fill from the centre
                Vector3 lp = new Vector3(Mathf.Cos(ang) * dist, shape.floorY + rad + (i % 3) * pr * 1.2f + (yolk ? pr * 2f : 0f), Mathf.Sin(ang) * dist);
                var go = new GameObject(yolk ? "Yolk" : "Drop");
                go.layer = owner.gameObject.layer;
                go.transform.position = T.TransformPoint(lp);
                var col = go.AddComponent<SphereCollider>(); col.radius = rad; col.sharedMaterial = s_Mat;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = yolk ? 0.02f : 0.004f;
                rb.linearDamping = Mathf.Lerp(0.1f, 3f, s.viscosity);
                rb.angularDamping = 1f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.maxDepenetrationVelocity = 0.4f;
                rb.solverIterations = 12;
                var vis = new GameObject("Vis");
                vis.transform.SetParent(go.transform, false);
                vis.transform.localScale = Vector3.one * rad * 2f * (yolk ? 1.1f : 1.75f); // overlap so droplets read as one liquid
                vis.AddComponent<MeshFilter>().sharedMesh = s_Sphere;
                var mr = vis.AddComponent<MeshRenderer>();
                if (baseMat != null) mr.sharedMaterial = baseMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.AddComponent<FluidDrop>().body = this;
                drops.Add(new Drop { rb = rb, vis = vis.transform, r = mr, yolk = yolk, radius = rad });
            }
            lastPos = T.position; prevRot = T.rotation;
            ownerRb = owner.GetComponent<Rigidbody>();
            foreach (var d in drops) { d.lastLocal = T.InverseTransformPoint(d.rb.position); d.inside = true; }
            initialCount = 0; float vol = 0;
            foreach (var d in drops) if (!d.yolk) { initialCount++; vol += DropVolume(d); }
            float depth = Mathf.Max(0.004f, shape.rimY - shape.floorY);
            float area = Mathf.PI * shape.floorRadius * shape.floorRadius;
            baseFill = Mathf.Clamp(vol / Mathf.Max(1e-5f, area), depth * 0.25f, depth * 0.6f);
            if (volumeMesh) BuildLiquid();
            ApplyColors();
        }

        // ---------------- Seamless liquid volume ----------------
        void BuildLiquid()
        {
            liquidGo = new GameObject("Liquid");
            liquidGo.layer = owner.gameObject.layer;
            liquidGo.transform.SetParent(owner.transform, false);
            liquidMesh = new Mesh { name = "LiquidVolume" };
            liquidMesh.MarkDynamic();
            liquidGo.AddComponent<MeshFilter>().sharedMesh = liquidMesh;
            var mr = liquidGo.AddComponent<MeshRenderer>();
            if (liquidMat != null) mr.sharedMaterial = liquidMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            liquidR = mr;
            // verts: floor ring [0..Seg), surface ring for the side [Seg..2Seg), surface ring for the top [2Seg..3Seg), top centre 3Seg
            lv = new Vector3[Seg * 3 + 1]; ln = new Vector3[lv.Length];
            var t = new System.Collections.Generic.List<int>();
            for (int k = 0; k < Seg; k++)
            {
                int k1 = (k + 1) % Seg;
                int a = Seg + k, b = Seg + k1, c = k, d = k1; // side: surface (top) -> floor (bottom)
                t.Add(a); t.Add(b); t.Add(d); t.Add(a); t.Add(d); t.Add(c);
                t.Add(Seg * 3); t.Add(Seg * 2 + k1); t.Add(Seg * 2 + k); // top fan
            }
            lt = t.ToArray();
            // UVs for the liquid shader: x = 1 where the liquid touches the wall (meniscus), y = 1 on the top surface
            var uv = new Vector2[lv.Length];
            for (int k = 0; k < Seg; k++) { uv[k] = new Vector2(1f, 0f); uv[Seg + k] = new Vector2(1f, 0f); uv[Seg * 2 + k] = new Vector2(1f, 1f); }
            uv[Seg * 3] = new Vector2(0f, 1f);
            liquidMesh.vertices = lv;
            liquidMesh.uv = uv;
            UpdateLiquidMesh();
        }

        float WallR(float y) => Mathf.Max(0.001f, shape.RadiusAt(y) - 0.0008f);

        // Level surface (a plane that stays horizontal in the world, plus slosh) cut by the container walls
        void UpdateLiquidMesh()
        {
            if (liquidMesh == null) return;
            var T = owner.transform;
            Vector3 nW = (Vector3.up + wob).normalized;
            Vector3 n = T.InverseTransformDirection(nW).normalized;
            float fillY = IsContinuous ? shape.floorY + Mathf.Min(LevelFor(Volume), shape.rimY - shape.floorY) : shape.floorY + baseFill * insideFrac;
            if (IsContinuous && n.y < 0.25f) { Vector2 h2 = new Vector2(n.x, n.z); h2 = (h2.sqrMagnitude > 1e-6f ? h2.normalized : Vector2.up) * 0.968f; n = new Vector3(h2.x, 0.25f, h2.y); }
            bool show = IsContinuous ? Volume > Capacity * 0.004f : (insideFrac > 0.03f && n.y > 0.3f);
            volumeShown = show;
            liquidGo.SetActive(show);
            if (!show) return;
            float fy = shape.floorY, ry = shape.rimY + 0.002f;
            float R0 = WallR(fy), kSlope = (WallR(shape.rimY) - R0) / Mathf.Max(1e-4f, shape.rimY - fy);
            for (int k = 0; k < Seg; k++)
            {
                float a = k * Mathf.PI * 2f / Seg;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float q = n.x * ca + n.z * sa;
                float den = q * kSlope + n.y;
                float y = Mathf.Abs(den) > 1e-4f ? (n.y * fillY - q * R0 + q * kSlope * fy) / den : ry;
                y = Mathf.Clamp(y, fy + 0.0005f, ry);
                float r = WallR(y);
                lv[k] = new Vector3(ca * R0, fy, sa * R0);
                lv[Seg + k] = new Vector3(ca * r, y, sa * r);
                lv[Seg * 2 + k] = lv[Seg + k];
            }
            lv[Seg * 3] = new Vector3(0, Mathf.Clamp(fillY, fy + 0.0005f, ry), 0);
            liquidMesh.vertices = lv;
            liquidMesh.triangles = lt;
            liquidMesh.RecalculateNormals();
            var norms = liquidMesh.normals;
            for (int k = Seg * 2; k <= Seg * 3; k++) norms[k] = n;
            liquidMesh.normals = norms;
            liquidMesh.RecalculateBounds();
        }

        // World plane of the liquid surface (for floating the yolk on top)
        bool SurfacePlane(out Vector3 point, out Vector3 normal)
        {
            var T = owner.transform;
            normal = (Vector3.up + wob).normalized;
            point = T.TransformPoint(new Vector3(0, shape.floorY + baseFill * insideFrac, 0));
            return volumeShown;
        }

        void LateUpdate()
        {
            if (owner == null || !volumeMesh) return;
            UpdateLiquidMesh();
            UpdateLiquidLook();
            bool hasPlane = SurfacePlane(out var pp, out var pn);
            foreach (var d in drops)
            {
                if (d.rb == null || d.vis == null || d.merged != null) continue;
                bool showDrop = !hasPlane || !d.inside || d.yolk;
                if (d.vis.gameObject.activeSelf != showDrop) d.vis.gameObject.SetActive(showDrop);
                if (!showDrop) continue;
                float baseScale = d.radius * 2f * (d.yolk ? 1.1f : 2.0f);
                if (d.yolk && hasPlane && d.inside)
                {
                    // the yolk floats on the egg white instead of being hidden inside it
                    float h = Vector3.Dot(d.rb.position - pp, pn);
                    d.vis.position = d.rb.position + pn * (-h + d.radius * 0.35f);
                    d.vis.localScale = Vector3.one * baseScale;
                    continue;
                }
                d.vis.localPosition = Vector3.zero;
                if (d.spilled && Time.time - d.spilledAt > spilledLifetime - 1f) continue; // fading out (Update shrinks it)
                // stretch along the motion so pouring reads as a stream, not a string of balls
                Vector3 v = d.rb.linearVelocity; float sp = v.magnitude;
                float stretch = 1f + Mathf.Clamp(sp * 0.035f / Mathf.Max(0.002f, d.radius), 0f, 2.5f);
                d.vis.rotation = sp > 0.05f ? Quaternion.LookRotation(v) : d.vis.rotation;
                d.vis.localScale = new Vector3(baseScale / Mathf.Sqrt(stretch), baseScale / Mathf.Sqrt(stretch), baseScale * stretch);
            }
        }

        // Liquid shader: ripples follow the slosh (and any stream pouring in), bubbles follow the pot temperature
        void UpdateLiquidLook()
        {
            float dt = Time.deltaTime;
            splash = Mathf.MoveTowards(splash, 0f, dt * 1.2f);
            float target = wobVel.magnitude * 0.35f + wob.magnitude * 3f + splash;
            float boilTarget = 0f;
            if (heat != null && s != null)
            {
                float temp = heat.AverageTemp;
                if (s.preset == FluidPreset.Water && heat.HasWater) boilTarget = Mathf.Clamp01(Mathf.InverseLerp(75f, 100f, temp)); // simmer -> rolling boil
                else if (s.preset == FluidPreset.Oil) target += Mathf.InverseLerp(120f, 200f, temp) * 0.5f;                         // hot oil shimmers
            }
            agitation = Mathf.Lerp(agitation, Mathf.Clamp(target, 0f, 3f), 1f - Mathf.Exp(-dt * (target > agitation ? 12f : 2.5f)));
            boil = Mathf.MoveTowards(boil, boilTarget, dt * 0.25f);
            if (liquidR == null || !volumeShown) return;
            if (Mathf.Abs(agitation - sentAgitation) < 0.01f && Mathf.Abs(boil - sentBoil) < 0.005f) return;
            sentAgitation = agitation; sentBoil = boil;
            liquidR.GetPropertyBlock(mpb);
            mpb.SetFloat("_Agitation", agitation); mpb.SetFloat("_Boil", boil);
            liquidR.SetPropertyBlock(mpb);
        }

        // Gradually change colour while cooking: k = 0 raw .. 1 fully 'c'
        public void SetTint(Color c, float k) { tint = c; tintAmount = Mathf.Clamp01(k); ApplyColors(); }

        void ApplyColors()
        {
            foreach (var d in drops)
            {
                if (d.r == null) continue;
                float k = Mathf.Clamp01(tintAmount * d.heatK);
                Color c = d.yolk ? Color.Lerp(yolkColor, tint, k * 0.5f) : Color.Lerp(baseColor, tint, k);
                float sm = 0.85f;
                if (hasDoneness)
                {
                    c = d.yolk ? DoneColor(yolkColor, SetYolk, d.heatK * 0.8f) : DoneColor(baseColor, SetWhite, d.heatK);
                    sm = d.yolk ? Mathf.Lerp(0.9f, 0.5f, Cooked) : DoneSmooth(d.heatK);
                }
                d.r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                mpb.SetFloat("_Smoothness", sm); mpb.SetFloat("_Glossiness", sm);
                d.r.SetPropertyBlock(mpb);
            }
            if (liquidR != null)
            {
                Color c = Cloudy(Color.Lerp(baseColor, tint, tintAmount));
                float sm = 0.92f, ab = Absorb;
                if (hasDoneness && s.preset != FluidPreset.Water)
                {
                    // Beaten egg / batter: sets from the bottom up, turns opaque, then browns
                    c = DoneColor(c, new Color(1f, 0.86f, 0.42f), 1f);
                    sm = DoneSmooth(1f); ab = Mathf.Lerp(Absorb, Mathf.Max(Absorb, 80f), Cooked);
                }
                liquidR.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                mpb.SetFloat("_Smoothness", sm); mpb.SetFloat("_Glossiness", sm);
                mpb.SetFloat("_Mode", 0f); mpb.SetFloat("_FloorY", shape.floorY); mpb.SetFloat("_Absorb", ab);
                mpb.SetFloat("_Agitation", agitation); mpb.SetFloat("_Boil", boil);
                liquidR.SetPropertyBlock(mpb);
            }
            foreach (var p in puddles)
            {
                if (p.r == null) continue;
                Color c = Cloudy(p.inContainer ? Color.Lerp(baseColor, tint, tintAmount) : baseColor);
                p.r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                mpb.SetFloat("_Smoothness", 0.96f); mpb.SetFloat("_Glossiness", 0.96f);
                mpb.SetFloat("_Mode", 0f); mpb.SetFloat("_FloorY", 0f); // puddle mesh sits on y = 0
                mpb.SetFloat("_Agitation", p.inContainer ? agitation : Mathf.Clamp(p.agitation + p.ripples.Count * 0.15f, 0f, 3f));
                mpb.SetFloat("_Absorb", p.inContainer ? Absorb : Mathf.Max(AbsorbFor(s.preset), CloudAbsorb)); mpb.SetFloat("_Boil", 0f);
                p.r.SetPropertyBlock(mpb);
            }
        }

        void FixedUpdate()
        {
            if (owner == null) return;
            var T = owner.transform;
            float dt = Time.fixedDeltaTime;
            Vector3 moved = T.position - lastPos;
            bool jump = moved.magnitude > carryDistance || Quaternion.Angle(prevRot, T.rotation) > carryAngle;
            containerVel = moved / Mathf.Max(dt, 1e-4f);
            if (jump && containerVel.magnitude > 3f) containerVel = containerVel.normalized * 3f; // a tracking glitch, not a real throw
            lastPos = T.position; prevRot = T.rotation;
            Vector3 accV = (containerVel - prevVel) / Mathf.Max(dt, 1e-4f);
            containerAcc = Mathf.Lerp(containerAcc, accV.magnitude, 0.3f);
            prevVel = containerVel;

            // Slosh: the surface leans against the acceleration and springs back (damped more for thick liquids)
            Vector3 accH = Vector3.ProjectOnPlane(Vector3.ClampMagnitude(accV, 30f), Vector3.up);
            Vector3 goal = Vector3.ClampMagnitude(-accH * sloshAmount, 0.45f);
            float damp = Mathf.Lerp(5f, 22f, s.viscosity);
            wobVel += ((goal - wob) * 140f - wobVel * damp) * dt;
            wob += wobVel * dt;
            wob = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(wob, Vector3.up), 0.5f);
            if (wobVel.magnitude > 2.2f && Time.time - lastSlosh > 0.6f && (IsContinuous ? Volume > Capacity * 0.1f : insideFrac > 0.1f))
            {
                lastSlosh = Time.time;
                CookingAudio.Play(Sfx.Slosh, T.position, Mathf.Clamp01(wobVel.magnitude / 8f) * 0.6f);
            }
            if (IsContinuous) { ContinuousStep(T, dt); return; }
            bool upright = !Pouring && Vector3.Angle(T.up, Vector3.up) < spillAngle;

            // Puddle in the container splashes back into droplets when tipped, poured or shaken
            if (containerPuddle != null && (Pouring || Vector3.Angle(T.up, Vector3.up) > spillAngle * 0.7f || containerAcc > shakeToBreak))
                BreakPuddle(containerPuddle);

            foreach (var d in drops)
            {
                if (d.spilled || d.rb == null || d.merged != null) continue;
                Vector3 lp = T.InverseTransformPoint(d.rb.position);
                // Big hand-tracking jump: the liquid moves WITH the container instead of being left behind / pushed through a wall
                if (jump && d.inside)
                {
                    lp = d.lastLocal;
                    d.rb.position = T.TransformPoint(lp);
                    d.rb.linearVelocity = containerVel;
                }
                float radial = new Vector2(lp.x, lp.z).magnitude;
                // Leak guard: below the rim, a droplet that was inside can't be in or past the wall / floor. Put it back.
                if (d.inside && lp.y < shape.rimY - d.radius * 0.5f)
                {
                    float wallR = shape.RadiusAt(Mathf.Max(lp.y, shape.floorY));
                    bool throughWall = radial > wallR + 0.0015f;
                    bool throughFloor = lp.y < shape.floorY - 0.0015f;
                    if (throughWall || throughFloor)
                    {
                        Vector3 outN = Vector3.zero;
                        if (throughWall && radial > 1e-5f)
                        {
                            float k = Mathf.Max(0.001f, wallR - d.radius) * 0.95f / radial;
                            outN += T.TransformDirection(new Vector3(lp.x, 0, lp.z) / radial);
                            lp.x *= k; lp.z *= k;
                        }
                        if (throughFloor) { lp.y = shape.floorY + d.radius; outN += -T.up; }
                        d.rb.position = T.TransformPoint(lp);
                        Vector3 rel = d.rb.linearVelocity - containerVel;
                        if (outN.sqrMagnitude > 1e-6f)
                        {
                            outN.Normalize();
                            float vn = Vector3.Dot(rel, outN);
                            if (vn > 0f) rel -= outN * vn * 1.3f; // bounce gently back in
                        }
                        d.rb.linearVelocity = containerVel + rel * 0.6f;
                        radial = new Vector2(lp.x, lp.z).magnitude;
                    }
                }
                float allowed = Mathf.Max(0.002f, shape.RadiusAt(lp.y) - d.radius);
                bool outside = radial > allowed + 0.004f || lp.y < shape.floorY + d.radius * 0.3f;
                if (upright)
                {
                    if (outside || lp.y > shape.rimY + 0.06f)
                    {
                        if (radial > allowed && radial > 1e-5f) { float k = allowed * 0.92f / radial; lp.x *= k; lp.z *= k; }
                        lp.y = Mathf.Clamp(lp.y, shape.floorY + d.radius, shape.rimY);
                        d.rb.position = T.TransformPoint(lp);
                        d.rb.linearVelocity = containerVel;
                    }
                }
                else if (radial > shape.rimRadius + 0.05f || lp.y < shape.floorY - 0.05f || lp.y > shape.rimY + 0.12f)
                {
                    d.spilled = true; d.spilledAt = Time.time;
                }
                lp = T.InverseTransformPoint(d.rb.position);
                radial = new Vector2(lp.x, lp.z).magnitude;
                // Inside = within the container's walls and below the opening (leaving is only possible over the rim)
                d.inside = !d.spilled && lp.y < shape.rimY + d.radius && lp.y > shape.floorY - 0.01f && radial < shape.RadiusAt(Mathf.Min(lp.y, shape.rimY)) + 0.004f;
                d.lastLocal = lp;
            }
            if (initialCount > 0)
            {
                int inN = 0;
                foreach (var d in drops) if (!d.yolk && d.rb != null && (d.merged != null ? d.merged.inContainer : d.inside)) inN++;
                insideFrac = Mathf.Lerp(insideFrac, inN / (float)initialCount, 0.25f);
            }

            float coh = s.cohesion * 45f, visc = s.viscosity * 6f;
            for (int i = 0; i < drops.Count; i++)
            {
                var a = drops[i]; if (a.rb == null || a.merged != null) continue;
                for (int j = i + 1; j < drops.Count; j++)
                {
                    var b = drops[j]; if (b.rb == null || b.merged != null) continue;
                    Vector3 d = b.rb.position - a.rb.position;
                    float rest = (a.radius + b.radius) * 1.1f, h = rest * 2.2f;
                    float dist = d.magnitude;
                    if (dist > h || dist < 1e-5f) continue;
                    Vector3 acc = (dist > rest ? d / dist * coh * (dist - rest) : Vector3.zero) + (b.rb.linearVelocity - a.rb.linearVelocity) * visc * dt * 10f;
                    a.rb.AddForce(acc, ForceMode.Acceleration);
                    b.rb.AddForce(-acc, ForceMode.Acceleration);
                }
            }

            UpdateHeatTint();
            if (mergeIntoPuddles) UpdateSettling(T, dt, upright);

            if (!reported && !Pouring && !string.IsNullOrEmpty(s.emptyContainerId) && SpilledFraction >= s.spillFraction)
            {
                reported = true;
                onMostlySpilled?.Invoke(this);
            }
        }

        void Update()
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                if (d.rb == null) { drops.RemoveAt(i); continue; }
                if (d.merged != null) continue; // the puddle decides when it goes
                bool gone = d.rb.position.y < -50f;
                if (!d.inside && LensWetness.InHead(d.rb.position, d.radius))
                {
                    LensWetness.Ensure().AddAt(d.rb.position, 0.25f + d.radius * 20f, d.r != null && d.r.sharedMaterial != null ? LiquidColor : baseColor);
                    gone = true;
                }
                if (d.spilled)
                {
                    float age = Time.time - d.spilledAt;
                    if (age > spilledLifetime - 1f && d.vis != null) d.vis.localScale *= 0.95f;
                    if (age > spilledLifetime) gone = true;
                }
                if (gone) { Destroy(d.rb.gameObject); drops.RemoveAt(i); }
            }
            for (int i = puddles.Count - 1; i >= 0; i--)
            {
                var p = puddles[i];
                if (p.go == null) { RemovePuddle(p, true); continue; }
                if (p.inContainer) continue;
                AnimatePuddle(p);
                float age = Time.time - p.lastAdded;
                if (age > spilledPuddleLifetime - 1.5f) { float k = Mathf.Clamp01((spilledPuddleLifetime - age) / 1.5f); SetPuddleSize(p, p.radius * Mathf.Max(0.05f, k)); }
                if (age > spilledPuddleLifetime) RemovePuddle(p, true);
            }
        }

        // ---------------- Heat zones on the food ----------------
        // Droplets over hotter pan zones colour faster than those near the cooler rim.
        void UpdateHeatTint()
        {
            if (heat == null || heat.Temps == null) return;
            float avg = Mathf.Max(0.05f, heat.FoodCookRate);
            bool changed = false;
            foreach (var d in drops)
            {
                if (d.rb == null || d.spilled || d.merged != null) continue;
                float k = Mathf.Clamp(heat.CookRate(heat.TempAt(d.rb.position)) / avg, 0.4f, 1.5f);
                if (heat.FoodCookRate < 0.05f) k = 1f;
                float nk = Mathf.Lerp(d.heatK, k, 0.05f);
                if (Mathf.Abs(nk - d.heatK) > 0.01f) { d.heatK = nk; changed = true; }
            }
            if (changed && tintAmount > 0f) ApplyColors();
        }

        // ---------------- Puddles ----------------
        void UpdateSettling(Transform T, float dt, bool upright)
        {
            int inside = 0, settled = 0;
            foreach (var d in drops)
            {
                if (d.rb == null || d.merged != null) continue;
                Vector3 rel = d.spilled ? d.rb.linearVelocity : d.rb.linearVelocity - containerVel;
                d.still = rel.magnitude < settleSpeed ? d.still + dt : 0f;
                if (d.spilled) { if (d.still > settleTime && !d.yolk) MergeSpilled(d); continue; }
                if (d.yolk) continue;
                inside++; if (d.still > settleTime) settled++;
            }
            // Merge the liquid inside the container once most of it has come to rest
            if (!volumeMesh && upright && Vector3.Angle(T.up, Vector3.up) < spillAngle * 0.5f && containerAcc < shakeToBreak * 0.5f && inside >= 3 && settled >= inside * 0.8f)
            {
                if (containerPuddle == null) containerPuddle = NewPuddle(T, true);
                Vector3 centre = Vector3.zero; int n = 0;
                foreach (var d in drops)
                {
                    if (d.rb == null || d.merged != null || d.spilled || d.yolk) continue;
                    centre += T.InverseTransformPoint(d.rb.position); n++;
                    AddToPuddle(containerPuddle, d);
                }
                LayoutContainerPuddle(T, n > 0 ? centre / n : Vector3.zero);
            }
        }

        float DropVolume(Drop d) { float r = d.radius * 1.35f; return 4.18879f * r * r * r; }
        float MinThickness => Mathf.Lerp(0.0022f, 0.007f, s.cohesion);

        void LayoutContainerPuddle(Transform T, Vector3 localCentre)
        {
            var p = containerPuddle; if (p == null) return;
            float maxR = shape.floorRadius * 0.97f;
            // thick, round blob for sticky liquids (raw egg), spreads over the whole floor for runny ones (water)
            float r = Mathf.Min(maxR, Mathf.Sqrt(p.volume / (Mathf.PI * MinThickness)));
            float h = 0;
            for (int i = 0; i < 4; i++)
            {
                h = p.volume / (Mathf.PI * r * r);
                r = Mathf.Min(r, shape.RadiusAt(shape.floorY + h) * 0.97f);
            }
            Vector2 c = new Vector2(localCentre.x, localCentre.z);
            float room = Mathf.Max(0f, shape.floorRadius - r);
            if (c.magnitude > room) c = c.normalized * room;
            p.go.transform.localPosition = new Vector3(c.x, shape.floorY + 0.0005f, c.y);
            p.go.transform.localRotation = Quaternion.identity;
            p.thickness = Mathf.Max(0.0015f, h);
            SetPuddleSize(p, r);
        }

        void MergeSpilled(Drop d)
        {
            Vector3 pos = d.rb.position;
            Transform parent = null; Vector3 normal = Vector3.up; Vector3 hitPoint = pos - Vector3.up * d.radius;
            bool found = false;
            foreach (var h in Physics.RaycastAll(pos + Vector3.up * 0.01f, Vector3.down, 0.01f + d.radius * 3f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.GetComponent<FluidDrop>() != null || h.collider.name == "Puddle") continue;
                if (!found || h.distance < (pos.y + 0.01f - hitPoint.y)) { hitPoint = h.point; normal = h.normal; found = true; parent = h.collider.attachedRigidbody != null ? h.collider.attachedRigidbody.transform : null; }
            }
            if (!found || Vector3.Dot(normal, Vector3.up) < 0.7f) return; // still sliding down something
            if (parent == null && KitchenAnchor.Instance != null) parent = KitchenAnchor.Instance.transform;

            Puddle target = null;
            foreach (var p in puddles)
            {
                if (p.inContainer || p.go == null || p.parent != parent) continue;
                Vector3 dd = p.go.transform.position - hitPoint;
                if (Mathf.Abs(dd.y) < 0.015f && new Vector2(dd.x, dd.z).magnitude < p.radius + 0.03f) { target = p; break; }
            }
            if (target == null)
            {
                target = NewPuddle(parent, false);
                target.go.transform.position = hitPoint + Vector3.up * 0.0005f;
                target.go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
            }
            else // drift the centre a little toward the new drop
                target.go.transform.position = Vector3.Lerp(target.go.transform.position, hitPoint + Vector3.up * 0.0005f, 1f / (target.members.Count + 2));
            MessTracker.AddSpill(hitPoint, DropVolume(d));
            AddToPuddle(target, d);
            target.thickness = MinThickness * 0.8f;
            SetPuddleSize(target, Mathf.Sqrt(target.volume / (Mathf.PI * target.thickness)));
        }

        Puddle NewPuddle(Transform parent, bool inContainer)
        {
            var go = new GameObject("Puddle");
            go.layer = owner.gameObject.layer;
            if (parent != null) go.transform.SetParent(parent, false);
            // Each puddle gets its own copy of the mesh so it can ripple like real water
            var pm = Instantiate(PuddleMesh()); pm.name = "PuddleWater"; pm.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = pm;
            var mr = go.AddComponent<MeshRenderer>();
            if (liquidMat != null) mr.sharedMaterial = liquidMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            // Liquid is not a solid: things (and your hand) go into it, nothing rests on top of it
            var col = go.AddComponent<MeshCollider>(); col.sharedMesh = PuddleMesh(); col.convex = true; col.isTrigger = true;
            var p = new Puddle { go = go, r = mr, col = col, inContainer = inContainer, parent = parent, lastAdded = Time.time, mesh = pm };
            p.baseV = pm.vertices; p.workV = (Vector3[])p.baseV.Clone();
            if (!inContainer) AddPuddleRipple(p, Vector2.zero, 0.5f); // lands with a little wave
            puddles.Add(p);
            return p;
        }

        void AddToPuddle(Puddle p, Drop d)
        {
            d.merged = p; d.still = 0;
            p.members.Add(d);
            p.volume += DropVolume(d);
            p.lastAdded = Time.time;
            d.rb.gameObject.SetActive(false);
            if (p.members.Count == 1) ApplyColors();
        }

        void SetPuddleSize(Puddle p, float radius)
        {
            p.radius = Mathf.Max(0.004f, radius);
            Vector3 ps = p.go.transform.parent != null ? p.go.transform.parent.lossyScale : Vector3.one;
            p.go.transform.localScale = new Vector3(p.radius / Mathf.Max(1e-4f, Mathf.Abs(ps.x)), p.thickness / Mathf.Max(1e-4f, Mathf.Abs(ps.y)), p.radius / Mathf.Max(1e-4f, Mathf.Abs(ps.z)));
            ApplyColors();
        }

        void AddPuddleRipple(Puddle p, Vector2 at, float strength)
        {
            if (p.ripples.Count >= 8) p.ripples.RemoveAt(0);
            p.ripples.Add(new Vector4(at.x, at.y, Time.time, strength));
        }

        // Travelling rings from every touch + a faint idle shimmer, so the puddle reads as liquid, not a solid disc
        void AnimatePuddle(Puddle p)
        {
            if (p.mesh == null || p.baseV == null) return;
            p.agitation = Mathf.MoveTowards(p.agitation, 0f, Time.deltaTime * 0.8f);
            for (int i = p.ripples.Count - 1; i >= 0; i--) if (Time.time - p.ripples[i].z > 2.5f) p.ripples.RemoveAt(i);
            if (p.ripples.Count == 0 && p.agitation <= 0f && p.lastRipple < 0f) return;
            float t = Time.time;
            float rM = Mathf.Max(0.005f, p.radius);
            float speed = 0.18f / rM;                     // wave speed ~18 cm/s, in unit-puddle space
            float k = 2f * Mathf.PI * rM / 0.012f;        // ~1.2 cm wavelength
            k = Mathf.Min(k, 40f);
            for (int i = 0; i < p.baseV.Length; i++)
            {
                Vector3 bv = p.baseV[i];
                if (bv.y < 0.02f) { p.workV[i] = bv; continue; }
                float h = 0f;
                Vector2 q = new Vector2(bv.x, bv.z);
                foreach (var r in p.ripples)
                {
                    float age = t - r.z;
                    float d = Vector2.Distance(q, new Vector2(r.x, r.y));
                    float front = age * speed;
                    float env = Mathf.Exp(-age * 1.8f) * Mathf.Exp(-Mathf.Abs(d - front) * 3f);
                    h += r.w * env * Mathf.Sin(k * (d - front));
                }
                h += p.agitation * 0.08f * Mathf.Sin(bv.x * 9f + t * 7f) * Mathf.Sin(bv.z * 8f - t * 6f);
                float edge = Mathf.Clamp01(bv.y * 1.5f); // edge stays put, the middle moves
                p.workV[i] = new Vector3(bv.x, bv.y + h * 0.35f * edge, bv.z);
            }
            p.mesh.vertices = p.workV;
            p.mesh.RecalculateNormals();
            if (p.ripples.Count == 0 && p.agitation <= 0f) { p.mesh.vertices = p.baseV; p.mesh.RecalculateNormals(); p.lastRipple = -1f; }
            if (p.r != null && Time.frameCount % 3 == 0)
            {
                p.r.GetPropertyBlock(mpb); mpb.SetFloat("_Agitation", Mathf.Clamp(p.agitation + p.ripples.Count * 0.15f, 0f, 3f)); p.r.SetPropertyBlock(mpb);
            }
        }

        // Turn a puddle back into moving droplets (tipped, poured or shaken)
        void BreakPuddle(Puddle p)
        {
            var T = owner.transform;
            Vector3 c = p.go != null ? p.go.transform.position : T.position;
            int i = 0;
            foreach (var d in p.members)
            {
                if (d.rb == null) continue;
                float a = i * 2.4f, dist = p.radius * 0.8f * Mathf.Sqrt((i + 0.5f) / Mathf.Max(1, p.members.Count)); i++;
                Vector3 off = (p.go != null ? p.go.transform.rotation : T.rotation) * new Vector3(Mathf.Cos(a) * dist, d.radius + p.thickness * 0.5f, Mathf.Sin(a) * dist);
                d.rb.gameObject.SetActive(true);
                d.rb.position = c + off; d.rb.transform.position = c + off;
                d.rb.linearVelocity = containerVel; d.merged = null; d.still = 0;
            }
            p.members.Clear();
            RemovePuddle(p, false);
        }

        void RemovePuddle(Puddle p, bool destroyMembers)
        {
            if (destroyMembers) foreach (var d in p.members) if (d.rb != null) { Destroy(d.rb.gameObject); drops.Remove(d); }
            if (p.go != null) Destroy(p.go);
            if (p.mesh != null) Destroy(p.mesh);
            puddles.Remove(p);
            if (containerPuddle == p) containerPuddle = null;
        }

        // Unit puddle: radius 1, height 1, flat bottom, soft dome top with a slightly wobbly edge
        static Mesh s_Puddle;
        static Mesh PuddleMesh()
        {
            if (s_Puddle != null) return s_Puddle;
            const int seg = 36, rings = 9;
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            v.Add(new Vector3(0, 1, 0)); uv.Add(new Vector2(0f, 1f)); // top centre
            for (int r = 1; r <= rings; r++)
            {
                float f = r / (float)rings;
                for (int k = 0; k < seg; k++)
                {
                    float a = k * Mathf.PI * 2 / seg;
                    float wob = 1f + (0.06f * Mathf.Sin(a * 3f) + 0.04f * Mathf.Sin(a * 5f + 1f)) * f * f; // irregular spill outline
                    float f2 = f * f, f4 = f2 * f2;
                    float y = Mathf.Sqrt(Mathf.Max(0f, 1f - f4 * f4)); // flat water film, thin meniscus edge (not a dome)
                    v.Add(new Vector3(Mathf.Cos(a) * f * wob, Mathf.Max(0.05f, y), Mathf.Sin(a) * f * wob));
                    uv.Add(new Vector2(f, 1f));
                }
            }
            for (int k = 0; k < seg; k++) { t.Add(0); t.Add(1 + (k + 1) % seg); t.Add(1 + k); }
            for (int r = 1; r < rings; r++)
                for (int k = 0; k < seg; k++)
                {
                    int a = 1 + (r - 1) * seg + k, b = 1 + (r - 1) * seg + (k + 1) % seg, c = a + seg, d = b + seg;
                    t.Add(a); t.Add(b); t.Add(d); t.Add(a); t.Add(d); t.Add(c);
                }
            int edge = 1 + (rings - 1) * seg, bc = v.Count;
            for (int k = 0; k < seg; k++) { var e = v[edge + k]; v.Add(new Vector3(e.x, 0, e.z)); uv.Add(new Vector2(1f, 0f)); }
            for (int k = 0; k < seg; k++)
            {
                int a = edge + k, b = edge + (k + 1) % seg, c = bc + k, d = bc + (k + 1) % seg;
                t.Add(a); t.Add(b); t.Add(d); t.Add(a); t.Add(d); t.Add(c);
            }
            int bottom = v.Count; v.Add(Vector3.zero); uv.Add(Vector2.zero);
            for (int k = 0; k < seg; k++) { t.Add(bottom); t.Add(bc + k); t.Add(bc + (k + 1) % seg); }
            s_Puddle = new Mesh { name = "Puddle" };
            s_Puddle.SetVertices(v); s_Puddle.SetUVs(0, uv); s_Puddle.SetTriangles(t, 0); s_Puddle.RecalculateNormals(); s_Puddle.RecalculateBounds();
            return s_Puddle;
        }

        // Only drops that left the container make a sound (landing on the counter, in the other pot...).
        // Drops knocking around inside a held container are silent: that constant ticking used to sound like crackling fire.
        public void OnDropImpact(Vector3 pos, float speed, Collider other, FluidDrop drop)
        {
            if (other == null || (ownerRb != null && other.attachedRigidbody == ownerRb)) return;
            Drop d = null; foreach (var x in drops) if (x.rb != null && x.rb.gameObject == drop.gameObject) { d = x; break; }
            if (d != null && d.inside) return;
            if (speed < 1f || Time.time - lastImpactSound < 0.25f) return;
            lastImpactSound = Time.time;
            CookingAudio.Play(Sfx.Splash, pos, Mathf.Clamp01(speed / 3f) * 0.5f);
        }

        void OnDestroy()
        {
            foreach (var p in puddles)
            {
                if (p.go == null) continue;
                float life = p.inContainer ? 0f : Mathf.Max(0.1f, spilledPuddleLifetime - (Time.time - p.lastAdded));
                if (life <= 0f) Destroy(p.go); else Destroy(p.go, life);
                foreach (var m in p.members) if (m.rb != null) { if (life <= 0f) Destroy(m.rb.gameObject); else Destroy(m.rb.gameObject, life); }
            }
            puddles.Clear();
            if (liquidGo != null) Destroy(liquidGo);
            if (stream != null) Destroy(stream.gameObject);
            if (liquidMesh != null) Destroy(liquidMesh);
            foreach (var d in drops)
            {
                if (d.rb == null || d.merged != null) continue;
                if (d.spilled) Destroy(d.rb.gameObject, Mathf.Max(0.1f, spilledLifetime - (Time.time - d.spilledAt)));
                else Destroy(d.rb.gameObject);
            }
            drops.Clear();
        }
    }

    // On each droplet: splash sound on impact
    public class FluidDrop : MonoBehaviour
    {
        public FluidBody body;
        void OnCollisionEnter(Collision c)
        {
            if (body != null && c.collider.GetComponent<FluidDrop>() == null) body.OnDropImpact(transform.position, c.relativeVelocity.magnitude, c.collider, this);
        }
    }
}
