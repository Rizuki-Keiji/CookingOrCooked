using UnityEngine;

namespace CookingMR
{
    // Visible doneness on solid food (fried egg, omelette, rice...). Sits on the item's "Food" object.
    //  - An overlay copy of the food mesh browns per vertex: the side that faces the pan browns first, from the
    //    thin edges inwards (lacy brown egg edges), then blackens.
    //  - It is local to the food, so after a flip the browned side is on top (and the other side starts browning).
    //  - Outside a cooking step, food left on a hot pan keeps cooking: it browns and finally burns by itself.
    [DisallowMultipleComponent]
    public class FoodDoneness : MonoBehaviour
    {
        [Tooltip("Pan temperature (°C) above which food left in the pan starts to brown on its own")]
        public float autoBrownTemp = 140f;
        [Tooltip("Seconds to burn completely at 100 °C above autoBrownTemp")]
        public float autoBurnSeconds = 30f;

        public float BurnBottom { get; private set; } // local underside
        public float BurnTop { get; private set; }    // local top side
        public float Cooked { get; private set; } = 1f;
        public bool FullyBurnt => Mathf.Max(BurnTop, BurnBottom) >= 0.999f;

        CookingItem item;
        Renderer food;
        MeshFilter ovMf; Mesh ov; Color32[] cols; float[] sideK, edgeK, noise;
        float lastDriven = -99f, lastBakeTop = -1f, lastBakeBottom = -1f;
        static Material s_Mat;

        public static FoodDoneness For(CookingItem it)
        {
            if (it == null || it.FoodRenderer == null) return null;
            var d = RuntimeUI.GetOrAdd<FoodDoneness>(it.FoodRenderer.gameObject);
            d.Bind(it);
            return d;
        }

        void Bind(CookingItem it)
        {
            item = it; food = it.FoodRenderer;
            if (ov == null) Build();
        }

        void Build()
        {
            var mf = GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            var src = mf.sharedMesh;
            var v = src.vertices; var n = src.normals;
            if (n == null || n.Length != v.Length) { var tmp = Instantiate(src); tmp.RecalculateNormals(); n = tmp.normals; Destroy(tmp); }
            var b = src.bounds;
            float maxR = Mathf.Max(1e-4f, Mathf.Max(b.extents.x, b.extents.z));
            var nv = new Vector3[v.Length];
            sideK = new float[v.Length]; edgeK = new float[v.Length]; noise = new float[v.Length]; cols = new Color32[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 c = new Vector3(b.center.x, v[i].y, b.center.z);
                nv[i] = c + (v[i] - c) * 1.01f + n[i] * 0.0006f; // just outside the food surface
                sideK[i] = n[i].y < -0.2f ? 0f : n[i].y > 0.2f ? 1f : 0.5f; // 0 = underside, 1 = top, 0.5 = rim
                float rr = new Vector2(v[i].x - b.center.x, v[i].z - b.center.z).magnitude / maxR;
                edgeK[i] = Mathf.Clamp01(rr);
                noise[i] = Mathf.PerlinNoise(v[i].x * 60f + 3.1f, v[i].z * 60f + 7.7f);
            }
            ov = new Mesh { name = "Doneness" };
            if (v.Length > 65000) ov.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            ov.vertices = nv;
            var tris = new System.Collections.Generic.List<int>();
            for (int s = 0; s < src.subMeshCount; s++) tris.AddRange(src.GetTriangles(s));
            ov.SetTriangles(tris, 0);
            ov.colors32 = cols; ov.RecalculateBounds();
            var go = new GameObject("Doneness");
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            ovMf = go.AddComponent<MeshFilter>(); ovMf.sharedMesh = ov;
            var mr = go.AddComponent<MeshRenderer>();
            if (s_Mat == null) s_Mat = RuntimeUI.MakeMaterial(Color.white); // vertex colour + alpha
            mr.sharedMaterial = s_Mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
            Bake(true);
        }

        // From a cooking step: burnt 0..1 over the step's burn window, applied to the side facing down
        public void Drive(float cooked, float burnt)
        {
            lastDriven = Time.time;
            Cooked = cooked;
            bool upright = Vector3.Dot(transform.up, Vector3.up) >= 0f;
            if (upright) { BurnBottom = Mathf.Max(BurnBottom, burnt); BurnTop = Mathf.Max(BurnTop, burnt * 0.25f); }
            else { BurnTop = Mathf.Max(BurnTop, burnt); BurnBottom = Mathf.Max(BurnBottom, burnt * 0.25f); }
            Bake(false);
        }

        public void SetBurn(float top, float bottom) { BurnTop = Mathf.Clamp01(top); BurnBottom = Mathf.Clamp01(bottom); Bake(true); }

        void Update()
        {
            if (food == null || !food.enabled || item == null) return;
            if (Time.time - lastDriven < 0.5f) return; // a cooking step is in charge
            var pan = item.GetComponent<PanHeat>();
            if (pan == null || pan.Temps == null) return;
            float t = pan.TempAt(transform.position);
            if (t <= autoBrownTemp) return;
            float rate = (t - autoBrownTemp) / 100f / Mathf.Max(1f, autoBurnSeconds) * Time.deltaTime;
            bool upright = Vector3.Dot(transform.up, Vector3.up) >= 0f;
            if (upright) BurnBottom = Mathf.Min(1f, BurnBottom + rate); else BurnTop = Mathf.Min(1f, BurnTop + rate);
            // Left on a hot pan: light smoke at first, darker as it browns and burns
            float bn = Mathf.Max(BurnTop, BurnBottom);
            CookSmoke.Report(item, Mathf.Lerp(0.18f, 1f, bn), bn);
            Bake(false);
        }

        static readonly Color Golden = new Color(0.78f, 0.52f, 0.2f), Brown = new Color(0.42f, 0.24f, 0.09f), Black = new Color(0.07f, 0.05f, 0.04f);

        void Bake(bool force)
        {
            if (ov == null) return;
            if (!force && Mathf.Abs(BurnTop - lastBakeTop) < 0.01f && Mathf.Abs(BurnBottom - lastBakeBottom) < 0.01f) return;
            lastBakeTop = BurnTop; lastBakeBottom = BurnBottom;
            for (int i = 0; i < cols.Length; i++)
            {
                float own = Mathf.Lerp(BurnBottom, BurnTop, sideK[i]);
                // the top sees the browned underside only at the thin, crispy edges
                float edgeFromOther = Mathf.SmoothStep(0f, 1f, (edgeK[i] - 0.7f) / 0.3f) * Mathf.Lerp(BurnTop, BurnBottom, sideK[i]) * 0.9f;
                float b = Mathf.Max(own, edgeFromOther);
                // edges and noisy spots go first
                float local = Mathf.Clamp01(b * 1.6f - (1f - edgeK[i]) * 0.55f + (noise[i] - 0.5f) * 0.35f);
                Color c = local < 0.45f ? Color.Lerp(Golden, Brown, local / 0.45f) : Color.Lerp(Brown, Black, (local - 0.45f) / 0.55f);
                c.a = Mathf.Clamp01(local * 1.4f) * 0.92f;
                cols[i] = c;
            }
            ov.colors32 = cols;
        }

        void OnDestroy() { if (ov != null) Destroy(ov); }
    }
}
