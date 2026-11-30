using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // One continuous pouring stream (from a tipped container or the sink tap).
    // Every physics step the owner calls Emit(): the stream follows a real ballistic arc from the lip,
    // gets thinner as it speeds up (same flow through a smaller cross-section), and stops where it hits something.
    // Drawn as one smooth tube, with a soft looping pour sound whose pitch rises as the receiving container fills.
    public class LiquidStream : MonoBehaviour
    {
        public enum Landing { None, Container, Drain, Surface }

        public bool Flowing => mr != null && mr.enabled;
        public CookingItem LandingItem { get; private set; }
        public float maxFallTime = 1.0f;
        [Tooltip("Liquid shader: how quickly the stream turns opaque with thickness (set by the pouring FluidBody)")]
        public float absorb = 0.3f;

        Mesh mesh; MeshRenderer mr; MaterialPropertyBlock mpb; AudioSource audioSrc;
        readonly List<Vector3> pts = new List<Vector3>(80);
        readonly List<float> rads = new List<float>(80);
        readonly List<Vector3> verts = new List<Vector3>(600);
        readonly List<int> tris = new List<int>(3600);
        float lastEmit = -10f, smoothFlow;
        const int Sides = 7;
        static AudioClip s_PourClip;
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        public static LiquidStream Create(string name, Material mat)
        {
            var go = new GameObject(name);
            var s = go.AddComponent<LiquidStream>();
            s.mesh = new Mesh { name = "Stream" }; s.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = s.mesh;
            s.mr = go.AddComponent<MeshRenderer>();
            if (mat != null) s.mr.sharedMaterial = mat;
            s.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            s.mr.enabled = false;
            s.mpb = new MaterialPropertyBlock();
            s.audioSrc = go.AddComponent<AudioSource>();
            s.audioSrc.playOnAwake = false; s.audioSrc.loop = true; s.audioSrc.spatialBlend = 1f;
            s.audioSrc.minDistance = 0.3f; s.audioSrc.maxDistance = 6f; s.audioSrc.rolloffMode = AudioRolloffMode.Linear;
            s.audioSrc.clip = PourClip();
            return s;
        }

        // flow in m³/s. ignore = the item pouring (its own colliders never stop the stream).
        public Landing Emit(Vector3 p0, Vector3 v0, float flow, Color color, CookingItem ignore, out CookingItem hitItem, out RaycastHit hit,
                            System.Func<CookingItem, float> fillOf = null, Transform ignoreRoot = null)
        {
            hitItem = null; hit = default;
            lastEmit = Time.time;
            smoothFlow = Mathf.Lerp(smoothFlow, flow, 0.3f);
            pts.Clear(); rads.Clear();
            Vector3 g = Physics.gravity, p = p0, v = v0;
            float dt = 0.012f;
            Landing land = Landing.None;
            pts.Add(p); rads.Add(Radius(smoothFlow, v.magnitude));
            int steps = Mathf.CeilToInt(maxFallTime / dt);
            for (int i = 0; i < steps; i++)
            {
                Vector3 np = p + v * dt + 0.5f * g * dt * dt;
                v += g * dt;
                Vector3 seg = np - p; float len = seg.magnitude;
                // Your head (wets the "lens") or your hand stops the stream before any surface does
                if (len > 1e-6f && LensWetness.SegmentHitsHead(p, np, out Vector3 headHit))
                {
                    pts.Add(headHit); rads.Add(Radius(smoothFlow, v.magnitude));
                    LensWetness.Ensure().AddAt(headHit, Mathf.Clamp(flow * Time.deltaTime * 4000f, 0.05f, 1.5f), color);
                    land = Landing.None;
                    break;
                }
                if (len > 1e-6f && HandFluidInteraction.SegmentHitsHand(p, np, out Vector3 handHit, out Vector3 handVel))
                {
                    pts.Add(handHit); rads.Add(Radius(smoothFlow, v.magnitude));
                    HandFluidInteraction.StreamOnHand(handHit, v, flow, color);
                    land = Landing.None;
                    break;
                }
                if (len > 1e-6f && FirstHit(p, seg / len, len, ignore, ignoreRoot, out hit))
                {
                    pts.Add(hit.point); rads.Add(Radius(smoothFlow, v.magnitude));
                    land = Classify(hit, ignore, out hitItem);
                    break;
                }
                p = np; pts.Add(p); rads.Add(Radius(smoothFlow, v.magnitude));
            }
            LandingItem = hitItem;
            BuildTube();
            mpb.SetColor("_BaseColor", color); mpb.SetColor("_Color", color);
            mpb.SetFloat("_Smoothness", 0.95f); mpb.SetFloat("_Glossiness", 0.95f);
            // Liquid shader: tube mode, thickness from the stream radius
            mpb.SetFloat("_Mode", 1f); mpb.SetFloat("_Absorb", absorb);
            mpb.SetFloat("_TubeThickness", Mathf.Clamp(Radius(smoothFlow, 1f) * 2f, 0.002f, 0.03f));
            mpb.SetFloat("_Agitation", 1f);
            mr.SetPropertyBlock(mpb);
            mr.enabled = true;

            // Sound: louder with more flow; filling a container raises the pitch (like filling a glass)
            Vector3 end = pts[pts.Count - 1];
            audioSrc.transform.position = end;
            float vol = Mathf.Clamp01(smoothFlow / 1.2e-4f) * 0.35f + (land == Landing.None ? 0f : 0.05f);
            audioSrc.volume = vol * (CookingAudio.Instance != null ? CookingAudio.Instance.volume : 1f);
            float fill = land == Landing.Container && fillOf != null ? fillOf(hitItem) : 0f;
            audioSrc.pitch = land == Landing.Container ? Mathf.Lerp(0.85f, 1.6f, fill) : land == Landing.Surface ? 0.8f : 0.95f;
            if (!audioSrc.isPlaying) audioSrc.Play();
            return land;
        }

        static float Radius(float flow, float speed) => Mathf.Clamp(Mathf.Sqrt(flow / (Mathf.PI * Mathf.Max(0.35f, speed))), 0.0012f, 0.02f);

        static bool FirstHit(Vector3 from, Vector3 dir, float len, CookingItem ignore, Transform ignoreRoot, out RaycastHit best)
        {
            best = default; bool found = false; float bd = float.MaxValue;
            int n = Physics.RaycastNonAlloc(from, dir, s_Hits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = s_Hits[i];
                if (h.collider == null || h.distance >= bd) continue;
                if (h.collider.GetComponent<FluidDrop>() != null || h.collider.name == "Puddle") continue;
                if (ignore != null && h.collider.transform.IsChildOf(ignore.transform)) continue;
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                best = h; bd = h.distance; found = true;
            }
            return found;
        }

        static Landing Classify(RaycastHit h, CookingItem ignore, out CookingItem item)
        {
            item = null;
            var sink = h.collider.GetComponentInParent<KitchenSink>();
            if (sink != null && sink.IsBasin(h.collider)) return Landing.Drain;
            var it = h.collider.GetComponentInParent<CookingItem>();
            if (it != null && it != ignore && !it.IsFixture && it.Id == "strainer") { item = it; return Landing.Drain; } // water runs through the saringan
            if (it != null && it != ignore && !it.IsFixture && it.Definition != null && CookingManager.Instance != null)
            {
                var cs = CookingManager.Instance.ShapeOf(it.Definition);
                if (cs.isContainer && Vector3.Dot(it.transform.up, Vector3.up) > 0.35f)
                {
                    Vector3 l = it.transform.InverseTransformPoint(h.point);
                    float radial = new Vector2(l.x, l.z).magnitude;
                    if (l.y > cs.floorY - 0.01f && l.y < cs.rimY + 0.012f && radial < cs.RadiusAt(Mathf.Min(l.y, cs.rimY)) + 0.004f)
                    { item = it; return Landing.Container; }
                }
            }
            return Landing.Surface;
        }

        void BuildTube()
        {
            verts.Clear(); tris.Clear();
            int n = pts.Count;
            if (n < 2) { mesh.Clear(); return; }
            Vector3 prevSide = Vector3.right;
            for (int i = 0; i < n; i++)
            {
                Vector3 fwd = i < n - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1];
                if (fwd.sqrMagnitude < 1e-10f) fwd = Vector3.down;
                fwd.Normalize();
                Vector3 side = Vector3.Cross(fwd, Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) > 0.95f ? prevSide : Vector3.up);
                if (side.sqrMagnitude < 1e-8f) side = prevSide;
                side.Normalize(); prevSide = side;
                Vector3 up = Vector3.Cross(side, fwd);
                // slight wobble so it doesn't look like a glass rod
                float r = rads[i] * (1f + 0.08f * Mathf.Sin(Time.time * 23f + i * 1.7f));
                if (i == 0) r *= 0.7f;
                for (int k = 0; k < Sides; k++)
                {
                    float a = k * Mathf.PI * 2f / Sides;
                    verts.Add(transform.InverseTransformPoint(pts[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * r));
                }
            }
            for (int i = 0; i < n - 1; i++)
                for (int k = 0; k < Sides; k++)
                {
                    int a = i * Sides + k, b = i * Sides + (k + 1) % Sides, c = a + Sides, d = b + Sides;
                    tris.Add(a); tris.Add(c); tris.Add(b); tris.Add(b); tris.Add(c); tris.Add(d);
                }
            mesh.Clear();
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }

        void Update()
        {
            if (mr != null && mr.enabled && Time.time - lastEmit > 0.08f)
            {
                mr.enabled = false; smoothFlow = 0f; LandingItem = null;
                if (audioSrc != null && audioSrc.isPlaying) audioSrc.Stop();
            }
        }

        void OnDestroy() { if (mesh != null) Destroy(mesh); }

        // Soft continuous pour: low-passed noise + gentle bubbling, seamless loop (no clicks, nothing crackly)
        static AudioClip PourClip()
        {
            if (s_PourClip != null) return s_PourClip;
            const int rate = 22050; int n = rate * 2;
            var data = new float[n]; float lp = 0f, lp2 = 0f;
            var rnd = new System.Random(7);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float w = (float)rnd.NextDouble() * 2f - 1f;
                lp = lp * 0.82f + w * 0.18f; lp2 = lp2 * 0.6f + lp * 0.4f;
                float bub = Mathf.Sin(2f * Mathf.PI * (300f + 180f * Mathf.Sin(t * 9f)) * t) * 0.08f * (0.5f + 0.5f * Mathf.Sin(t * 13f));
                data[i] = (lp2 * 1.6f + bub) * 0.6f;
            }
            int fade = rate / 10; // crossfade the ends so the loop is seamless
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; data[i] = data[i] * k + data[n - fade + i] * (1f - k); }
            s_PourClip = AudioClip.Create("Placeholder_pour", n - fade, 1, rate, false);
            var trimmed = new float[n - fade]; System.Array.Copy(data, trimmed, n - fade);
            s_PourClip.SetData(trimmed, 0);
            return s_PourClip;
        }
    }
}
