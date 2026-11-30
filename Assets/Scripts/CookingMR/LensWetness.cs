using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CookingMR
{
    // Liquid on your head / face = wet "glasses", not a grey wall.
    //  - Liquid that reaches the head sphere (pour stream, splashes, droplets) never draws in front of the eyes any more;
    //    it becomes droplets on a see-through lens attached to the camera.
    //  - The lens is tinted with the liquid's colour (water = faint, beaten egg = yellow, rice water = milky) and
    //    refracts + blurs what is behind each drop (scene colour), like rain on glasses. Drops run down and dry up.
    //  - In passthrough (MR) the app can't read or blur the camera feed, so drops are drawn as a faint tinted,
    //    refracting film with highlights instead; virtual objects behind them are still blurred.
    // Created on demand. Tune on the "LensWetness" object.
    public class LensWetness : MonoBehaviour
    {
        public static LensWetness Instance { get; private set; }

        [Tooltip("Head sphere radius (m). Liquid inside it wets the lens")]
        public float headRadius = 0.11f;
        [Tooltip("Seconds for a drop to dry up")]
        public float dryTime = 6f;
        [Tooltip("How fast big drops run down (uv per second)")]
        public float runSpeed = 0.18f;
        [Tooltip("Blur under the drops (fraction of the screen)")]
        public float blur = 0.012f;
        [Range(0f, 1f)] public float maxOpacity = 0.85f;

        const int N = 96;
        class LDrop { public Vector2 uv; public float r, vol, vy, age; }
        readonly List<LDrop> drops = new List<LDrop>();
        Texture2D tex; Color32[] px; float[] h, film;
        Color tint = new Color(0.85f, 0.92f, 1f, 1f);
        GameObject quad; Material mat; Camera cam;
        float nextBake; bool passthrough, dirty;
        static readonly int WetTexId = Shader.PropertyToID("_WetTex"), TintId = Shader.PropertyToID("_Tint"),
            AmountId = Shader.PropertyToID("_Amount"), BlurId = Shader.PropertyToID("_BlurRadius"),
            SceneId = Shader.PropertyToID("_UseScene"), OpacityId = Shader.PropertyToID("_MaxOpacity");

        public float Wetness { get; private set; }

        public static LensWetness Ensure()
        {
            if (Instance == null) new GameObject("LensWetness").AddComponent<LensWetness>();
            return Instance;
        }

        static Vector3 HeadCentre(Transform h) => h.position - h.forward * 0.035f;

        public static bool InHead(Vector3 p, float extra = 0f)
        {
            var h = RuntimeUI.Head();
            if (h == null) return false;
            float r = (Instance != null ? Instance.headRadius : 0.11f) + extra;
            return (p - HeadCentre(h)).sqrMagnitude < r * r;
        }

        // Segment a->b against the head sphere
        public static bool SegmentHitsHead(Vector3 a, Vector3 b, out Vector3 point)
        {
            point = default;
            var h = RuntimeUI.Head();
            if (h == null) return false;
            float r = Instance != null ? Instance.headRadius : 0.11f;
            Vector3 c = HeadCentre(h), d = b - a, m = a - c;
            float len2 = d.sqrMagnitude; if (len2 < 1e-10f) return false;
            float bq = Vector3.Dot(m, d), cq = m.sqrMagnitude - r * r;
            if (cq <= 0f) { point = a; return true; }
            float disc = bq * bq - len2 * cq; if (disc < 0f) return false;
            float t = (-bq - Mathf.Sqrt(disc)) / len2;
            if (t < 0f || t > 1f) return false;
            point = a + d * t; return true;
        }

        void Awake()
        {
            Instance = this;
            tex = new Texture2D(N, N, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "LensWet" };
            px = new Color32[N * N]; h = new float[N * N]; film = new float[N * N];
            var sh = Shader.Find("CookingMR/LensWet");
            if (sh == null) { Debug.LogWarning("[LensWetness] Shader CookingMR/LensWet not found (Assets/Resources/Shaders). Lens effect disabled."); enabled = false; return; }
            mat = new Material(sh) { renderQueue = 4000 };
            mat.SetTexture(WetTexId, tex);
        }

        void EnsureQuad()
        {
            var c = Camera.main;
            if (c == null) return;
            if (cam == c && quad != null) return;
            cam = c;
            passthrough = cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor.a < 0.01f;
            // Full VR: let the lens refract + blur the real rendered scene. (MR: the passthrough feed isn't readable.)
            if (!passthrough)
            {
                var urp = UniversalRenderPipeline.asset;
                if (urp != null && !urp.supportsCameraOpaqueTexture) urp.supportsCameraOpaqueTexture = true;
            }
            if (quad == null)
            {
                quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "WetLens";
                var col = quad.GetComponent<Collider>(); if (col != null) Destroy(col);
                var mr = quad.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            }
            quad.transform.SetParent(cam.transform, false);
            float dist = Mathf.Max(cam.nearClipPlane * 1.5f, 0.02f) + 0.01f;
            float hgt = 2f * dist * Mathf.Tan(Mathf.Clamp(cam.fieldOfView, 60f, 130f) * 0.5f * Mathf.Deg2Rad) * 1.35f;
            quad.transform.localPosition = new Vector3(0, 0, dist);
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(hgt * Mathf.Max(1f, cam.aspect), hgt, 1f);
            quad.layer = cam.gameObject.layer;
        }

        // Liquid hit the head at a world point: drops where it hit (top of the head = from the top of the lens)
        public void AddAt(Vector3 world, float amount, Color c)
        {
            if (!enabled) return;
            var hd = RuntimeUI.Head();
            Vector2 centre = new Vector2(0.5f, 0.5f);
            if (hd != null)
            {
                Vector3 l = hd.InverseTransformPoint(world);
                centre = new Vector2(Mathf.Clamp01(0.5f + l.x / 0.16f), Mathf.Clamp01(0.5f + l.y / 0.12f));
            }
            amount = Mathf.Clamp(amount, 0.02f, 2f);
            float w = Mathf.Clamp01(amount * 0.5f);
            tint = Color.Lerp(tint, c, Wetness < 0.02f ? 1f : w);
            int n = Mathf.Clamp(Mathf.RoundToInt(1 + amount * 5f), 1, 10);
            for (int i = 0; i < n && drops.Count < 70; i++)
            {
                var d = new LDrop
                {
                    uv = centre + Random.insideUnitCircle * (0.12f + amount * 0.18f),
                    r = Random.Range(0.025f, 0.05f) * Mathf.Lerp(0.8f, 1.6f, Mathf.Clamp01(amount)),
                };
                d.vol = 1f; drops.Add(d);
            }
            // a big splash leaves a general watery film too
            for (int i = 0; i < film.Length; i++) film[i] = Mathf.Min(1f, film[i] + amount * 0.08f);
            dirty = true;
        }

        public void Clear() { drops.Clear(); System.Array.Clear(film, 0, film.Length); dirty = true; }

        void Update()
        {
            EnsureQuad();
            if (quad == null) return;
            float dt = Time.deltaTime;
            float dryK = dt / Mathf.Max(0.5f, dryTime);
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                d.age += dt;
                if (d.r > 0.032f) d.vy = Mathf.MoveTowards(d.vy, runSpeed * (d.r / 0.05f), dt * 0.4f); // big drops run down
                d.uv.y -= d.vy * dt;
                d.uv.x += Mathf.Sin(d.age * 3f + i) * 0.004f * d.vy;
                if (d.vy > 0.01f) { int fx = (int)(d.uv.x * N), fy = (int)((d.uv.y + 0.02f) * N); if (fx >= 0 && fx < N && fy >= 0 && fy < N) film[fy * N + fx] = Mathf.Min(1f, film[fy * N + fx] + 0.35f); } // wet trail
                d.vol -= dryK; d.r = Mathf.Max(0.005f, d.r - dryK * 0.01f);
                if (d.vol <= 0f || d.uv.y < -0.1f) drops.RemoveAt(i);
            }
            // merge touching drops (they grow and run)
            for (int i = 0; i < drops.Count; i++)
                for (int j = drops.Count - 1; j > i; j--)
                    if ((drops[i].uv - drops[j].uv).magnitude < (drops[i].r + drops[j].r) * 0.6f)
                    {
                        var a = drops[i]; var b = drops[j];
                        a.r = Mathf.Min(0.09f, Mathf.Sqrt(a.r * a.r + b.r * b.r)); a.uv = (a.uv + b.uv) * 0.5f; a.vol = Mathf.Max(a.vol, b.vol);
                        drops.RemoveAt(j);
                    }
            float filmSum = 0f;
            for (int i = 0; i < film.Length; i++) { film[i] = Mathf.Max(0f, film[i] - dryK * 1.5f); filmSum += film[i]; }
            Wetness = Mathf.Clamp01(drops.Count * 0.08f + filmSum / film.Length * 2f);
            bool on = Wetness > 0.003f;
            var r = quad.GetComponent<MeshRenderer>();
            if (r.enabled != on) r.enabled = on;
            if (!on) return;
            if (Time.time >= nextBake || dirty) { nextBake = Time.time + 1f / 30f; dirty = false; Bake(); }
            mat.SetColor(TintId, tint);
            mat.SetFloat(AmountId, Mathf.Clamp01(0.35f + Wetness));
            mat.SetFloat(BlurId, blur);
            mat.SetFloat(SceneId, passthrough ? 0f : 1f);
            mat.SetFloat(OpacityId, maxOpacity);
        }

        // Height field of the drops -> normal (rg), thickness (b), coverage (a)
        void Bake()
        {
            System.Array.Clear(h, 0, h.Length);
            foreach (var d in drops)
            {
                int x0 = Mathf.Max(0, (int)((d.uv.x - d.r) * N)), x1 = Mathf.Min(N - 1, (int)((d.uv.x + d.r) * N) + 1);
                int y0 = Mathf.Max(0, (int)((d.uv.y - d.r * 1.15f) * N)), y1 = Mathf.Min(N - 1, (int)((d.uv.y + d.r) * N) + 1);
                float hv = Mathf.Clamp01(d.vol) * 0.7f + 0.3f;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = (x + 0.5f) / N - d.uv.x, dy = (y + 0.5f) / N - d.uv.y;
                        if (dy < 0f) dy *= 0.87f; // a bit heavier at the bottom
                        float q = 1f - (dx * dx + dy * dy) / (d.r * d.r);
                        if (q <= 0f) continue;
                        int k = y * N + x;
                        h[k] = Mathf.Max(h[k], Mathf.Sqrt(q) * hv);
                    }
            }
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int k = y * N + x;
                    float f = film[k] * 0.25f;
                    float hk = h[k] + f;
                    float hx = (x < N - 1 ? h[k + 1] + film[k + 1] * 0.25f : hk) - (x > 0 ? h[k - 1] + film[k - 1] * 0.25f : hk);
                    float hy = (y < N - 1 ? h[k + N] + film[k + N] * 0.25f : hk) - (y > 0 ? h[k - N] + film[k - N] * 0.25f : hk);
                    float cover = Mathf.Clamp01(h[k] * 3f + film[k] * 0.6f);
                    px[k] = new Color32((byte)Mathf.Clamp(128 + hx * 300f, 0, 255), (byte)Mathf.Clamp(128 + hy * 300f, 0, 255),
                                        (byte)Mathf.Clamp(hk * 255f, 0, 255), (byte)(cover * 255f));
                }
            tex.SetPixels32(px); tex.Apply(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (tex != null) Destroy(tex);
            if (mat != null) Destroy(mat);
            if (quad != null) Destroy(quad);
        }
    }
}
