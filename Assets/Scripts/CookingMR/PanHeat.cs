using UnityEngine;

namespace CookingMR
{
    // Real-time temperature of a pan / pot floor, split into zones (a centre zone + rings of sectors).
    //  - Each zone takes heat from whatever burner flame is under that exact spot (StoveBurner.HeatFluxAt),
    //    loses heat to the air, and shares heat with its neighbours (conduction).
    //  - So the part over the flame ring gets hottest, the rim stays cooler, and a pan pushed half off
    //    the burner only heats on one side. Take it off and it cools down gradually (carry-over cooking).
    //  - Food cooks at a speed that depends on the temperature under it (FoodCookRate):
    //    below 'cookStartTemp' nothing happens, at 'idealTemp' it's normal speed, hotter = faster (and burns sooner).
    //  - A glow overlay on the pan floor shows the zones (yellow -> orange -> red). Turn off with showZones.
    // Added automatically to Pan and Pot items.
    [DisallowMultipleComponent]
    public class PanHeat : MonoBehaviour
    {
        [Header("Temperatures (°C)")]
        public float ambient = 22f;
        public float cookStartTemp = 70f;
        [Tooltip("At this food temperature, cooking runs at the recipe's normal speed")]
        public float idealTemp = 165f;
        public float maxTemp = 320f;
        [Header("Heat transfer")]
        [Tooltip("°C per second gained at full flame")]
        public float heatGain = 95f;
        [Tooltip("Fraction of (temp - ambient) lost per second")]
        public float coolRate = 0.3f;
        [Tooltip("How fast neighbouring zones even out")]
        public float conduction = 1.2f;
        [Tooltip("Food/liquid in the pan slows heating (water also caps at 100 °C)")]
        public float foodLoad = 0.25f;
        [Header("Zones")]
        [Range(1, 4)] public int rings = 3;
        [Range(4, 12)] public int sectors = 8;
        public bool showZones = true;

        public float[] Temps { get; private set; }
        public float AverageTemp { get; private set; }
        public float MaxZoneTemp { get; private set; }
        public float FoodTemp { get; private set; }   // average under the food (centre area weighted)
        public bool HasWater { get; set; }

        ContainerShape shape;
        Vector3[] localPos;
        int[][] neighbours;
        Mesh overlay; Color[] colors; GameObject overlayGo;
        CookingItem item;
        float[] next;

        public void Setup(CookingItem owner, ContainerShape cs)
        {
            item = owner;
            shape = cs.isContainer ? cs : new ContainerShape { isContainer = true, floorY = 0.005f, rimY = 0.04f, floorRadius = 0.09f, rimRadius = 0.1f };
            int n = 1 + rings * sectors;
            Temps = new float[n]; localPos = new Vector3[n]; neighbours = new int[n][];
            for (int i = 0; i < n; i++) Temps[i] = ambient;
            localPos[0] = new Vector3(0, shape.floorY, 0);
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < sectors; s++)
                {
                    float rad = shape.floorRadius * (r + 1f) / (rings + 0.35f);
                    float a = (s + (r % 2) * 0.5f) * Mathf.PI * 2f / sectors;
                    localPos[Idx(r, s)] = new Vector3(Mathf.Cos(a) * rad, shape.floorY, Mathf.Sin(a) * rad);
                }
            for (int i = 0; i < n; i++)
            {
                var list = new System.Collections.Generic.List<int>();
                if (i == 0) { for (int s = 0; s < sectors; s++) list.Add(Idx(0, s)); }
                else
                {
                    int r = (i - 1) / sectors, s = (i - 1) % sectors;
                    list.Add(Idx(r, (s + 1) % sectors)); list.Add(Idx(r, (s + sectors - 1) % sectors));
                    if (r == 0) list.Add(0); else list.Add(Idx(r - 1, s));
                    if (r < rings - 1) list.Add(Idx(r + 1, s));
                }
                neighbours[i] = list.ToArray();
            }
            if (showZones) BuildOverlay();
            // Steam, boiling sound and overheated-oil smoke for this pan/pot
            RuntimeUI.GetOrAdd<PotBoil>(gameObject).Setup(owner, cs);
        }

        int Idx(int ring, int sector) => 1 + ring * sectors + sector;

        // Temperature of the pan floor nearest to a world point
        public float TempAt(Vector3 world)
        {
            if (Temps == null) return ambient;
            Vector3 lp = transform.InverseTransformPoint(world); lp.y = shape.floorY;
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < localPos.Length; i++) { float d = (localPos[i] - lp).sqrMagnitude; if (d < bd) { bd = d; best = i; } }
            return Temps[best];
        }

        // 0 below cookStartTemp, 1 at idealTemp, keeps rising above (2 at idealTemp + the same gap again)
        public float CookRate(float t) => Mathf.Max(0f, (t - cookStartTemp) / Mathf.Max(1f, idealTemp - cookStartTemp));
        public float FoodCookRate => CookRate(FoodTemp);

        void FixedUpdate()
        {
            if (Temps == null) return;
            float dt = Time.fixedDeltaTime;
            bool upright = Vector3.Dot(transform.up, Vector3.up) > 0.6f;
            bool hasFood = item != null && (item.Fluid != null || item.FoodRenderer != null);
            float load = hasFood ? 1f - foodLoad : 1f;
            float sum = 0, mx = 0, foodSum = 0, foodW = 0;
            int n = Temps.Length;
            if (next == null || next.Length != n) next = new float[n];
            for (int i = 0; i < n; i++)
            {
                float flux = upright ? StoveBurner.TotalFluxAt(transform.TransformPoint(localPos[i]) - transform.up * 0.004f) : 0f;
                float t = Temps[i];
                t += (flux * heatGain * load - (t - ambient) * coolRate) * dt;
                float nb = 0; foreach (int j in neighbours[i]) nb += Temps[j];
                nb /= neighbours[i].Length;
                t += (nb - Temps[i]) * conduction * dt;
                if (HasWater) t = Mathf.Min(t, 100f);
                next[i] = Mathf.Clamp(t, ambient - 5f, maxTemp);
            }
            for (int i = 0; i < n; i++)
            {
                Temps[i] = next[i]; sum += next[i]; mx = Mathf.Max(mx, next[i]);
                float w = i == 0 ? 2f : (i - 1) / sectors == rings - 1 ? 0.5f : 1f; // food sits mostly in the middle
                foodSum += next[i] * w; foodW += w;
            }
            AverageTemp = sum / n; MaxZoneTemp = mx; FoodTemp = foodSum / foodW;
        }

        void Update() { if (overlay != null) UpdateOverlay(); }

        // ---------------- Zone glow ----------------
        void BuildOverlay()
        {
            int n = localPos.Length;
            overlay = new Mesh { name = "HeatZones" };
            // one small fan per zone, radius ~ zone spacing
            var v = new System.Collections.Generic.List<Vector3>(); var tri = new System.Collections.Generic.List<int>();
            const int seg = 8;
            float zr = shape.floorRadius / (rings + 0.35f) * 0.75f;
            for (int i = 0; i < n; i++)
            {
                int c = v.Count; v.Add(localPos[i] + Vector3.up * 0.0012f);
                for (int k = 0; k < seg; k++) { float a = k * Mathf.PI * 2 / seg; v.Add(localPos[i] + new Vector3(Mathf.Cos(a) * zr, 0.0012f, Mathf.Sin(a) * zr)); }
                for (int k = 0; k < seg; k++) { tri.Add(c); tri.Add(c + 1 + (k + 1) % seg); tri.Add(c + 1 + k); }
            }
            overlay.SetVertices(v); overlay.SetTriangles(tri, 0); overlay.RecalculateBounds();
            colors = new Color[v.Count];
            overlayGo = new GameObject("HeatZones");
            overlayGo.layer = gameObject.layer;
            overlayGo.transform.SetParent(transform, false);
            overlayGo.AddComponent<MeshFilter>().sharedMesh = overlay;
            var mr = overlayGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = RuntimeUI.MakeMaterial(Color.white); // Sprites/Default: vertex colours + alpha
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false;
        }

        public static Color HeatColor(float t)
        {
            if (t < 50f) return new Color(1f, 0.9f, 0.4f, 0f);
            if (t < 110f) return Color.Lerp(new Color(1f, 0.9f, 0.4f, 0f), new Color(1f, 0.85f, 0.3f, 0.35f), (t - 50f) / 60f);
            if (t < 180f) return Color.Lerp(new Color(1f, 0.85f, 0.3f, 0.35f), new Color(1f, 0.5f, 0.1f, 0.55f), (t - 110f) / 70f);
            return Color.Lerp(new Color(1f, 0.5f, 0.1f, 0.55f), new Color(1f, 0.12f, 0.05f, 0.75f), (t - 180f) / 100f);
        }

        void UpdateOverlay()
        {
            if (overlayGo.activeSelf != showZones) overlayGo.SetActive(showZones);
            if (!showZones) return;
            const int per = 9;
            for (int i = 0; i < Temps.Length; i++)
            {
                Color c = HeatColor(Temps[i]);
                Color edge = c; edge.a *= 0.15f; // soft blend between zones
                colors[i * per] = c;
                for (int k = 1; k < per; k++) colors[i * per + k] = edge;
            }
            overlay.colors = colors;
        }

        void OnDestroy() { if (overlay != null) Destroy(overlay); }
    }
}
