using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Inner volume of a container item (bowl, pan, pot...) in the item's local space. Used by colliders and fluids.
    public struct ContainerShape
    {
        public bool isContainer;
        public float floorY, rimY, floorRadius, rimRadius;
        public float RadiusAt(float y) => Mathf.Lerp(floorRadius, rimRadius, Mathf.Clamp01(Mathf.InverseLerp(floorY, rimY, y)));
    }

    // Builds the code-made placeholder models (real pan with handle, plate, bowl, egg, whisk, shaker...) in meters.
    // Submesh 0 = main colour, submesh 1 = secondary colour (handle, cap, yolk).
    // To use your own model, put it in the item's 'Model' field: colliders and fluid volume still follow Shape + Size.
    public static class ItemMeshes
    {
        class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<int>[] s = { new List<int>(), new List<int>() };
            public float upNormalBias; // 0 = normal shading, >0 = normals lean up (softer, brighter clumped surfaces)
            public void Tri(int sub, int a, int b, int c) { s[sub].Add(a); s[sub].Add(b); s[sub].Add(c); }
            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v);
                m.subMeshCount = 2;
                m.SetTriangles(s[0], 0); m.SetTriangles(s[1], 1);
                m.RecalculateNormals(); m.RecalculateBounds();
                if (upNormalBias > 0f)
                {
                    // Bends normals toward +Y so tiny bumpy detail (rice grains) doesn't shade itself black
                    var ns = new List<Vector3>(); m.GetNormals(ns);
                    for (int i = 0; i < ns.Count; i++) ns[i] = Vector3.Lerp(ns[i], Vector3.up, upNormalBias).normalized;
                    m.SetNormals(ns);
                }
                return m;
            }

            // Surface of revolution around local Y. Repeat a profile point to get a hard edge.
            public void Lathe(int sub, Vector2[] prof, int seg, Vector3 offset, System.Func<float, float, float> radiusNoise = null)
            {
                int start = v.Count;
                for (int i = 0; i < prof.Length; i++)
                    for (int j = 0; j <= seg; j++)
                    {
                        float a = j / (float)seg * Mathf.PI * 2f;
                        float r = prof[i].x;
                        if (radiusNoise != null && r > 0) r *= radiusNoise(a, prof[i].y);
                        v.Add(offset + new Vector3(Mathf.Cos(a) * r, prof[i].y, Mathf.Sin(a) * r));
                    }
                int row = seg + 1;
                for (int i = 0; i < prof.Length - 1; i++)
                    for (int j = 0; j < seg; j++)
                    {
                        int a = start + i * row + j, b = a + 1, c = a + row, d = c + 1;
                        Tri(sub, a, c, d); Tri(sub, a, d, b);
                    }
            }

            public void Box(int sub, Vector3 center, Vector3 size, Quaternion rot)
            {
                Vector3 h = size * 0.5f;
                Vector3[] ns = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
                foreach (var n in ns)
                {
                    Vector3 u = Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up;
                    Vector3 w = Vector3.Cross(u, n);
                    Vector3 sn = Vector3.Scale(n, h), su = Vector3.Scale(u, h), sw = Vector3.Scale(w, h);
                    int i0 = v.Count;
                    v.Add(center + rot * (sn - su - sw)); v.Add(center + rot * (sn - su + sw));
                    v.Add(center + rot * (sn + su + sw)); v.Add(center + rot * (sn + su - sw));
                    Tri(sub, i0, i0 + 1, i0 + 2); Tri(sub, i0, i0 + 2, i0 + 3);
                }
            }
        }

        const float Wall = 0.005f;
        const int Seg = 32;
        static Vector2 P(float r, float y) => new Vector2(r, y);

        static Vector2[] Ellipsoid(float rx, float ry, int n, float pinchTop = 0f)
        {
            var p = new Vector2[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n * Mathf.PI;
                float r = Mathf.Sin(t) * rx * (1f - pinchTop * (t / Mathf.PI));
                p[i] = new Vector2(i == 0 || i == n ? 0f : r, -Mathf.Cos(t) * ry);
            }
            return p;
        }

        // One rice grain: a small elongated ellipsoid (6 x 3 low-poly ring), placed at 'c' with rotation 'q'
        static void Grain(MB b, int sub, Vector3 c, Quaternion q, float len, float wid)
        {
            int start = b.v.Count;
            const int ring = 5;
            b.v.Add(c + q * new Vector3(0, 0, len * 0.5f));
            for (int k = 0; k < 2; k++)
            {
                float z = k == 0 ? len * 0.2f : -len * 0.2f;
                for (int j = 0; j < ring; j++)
                {
                    float a = j * Mathf.PI * 2f / ring;
                    b.v.Add(c + q * new Vector3(Mathf.Cos(a) * wid * 0.5f, Mathf.Sin(a) * wid * 0.42f, z));
                }
            }
            b.v.Add(c + q * new Vector3(0, 0, -len * 0.5f));
            int tip = start, r0 = start + 1, r1 = start + 1 + ring, tail = start + 1 + ring * 2;
            for (int j = 0; j < ring; j++)
            {
                int j2 = (j + 1) % ring;
                b.Tri(sub, tip, r0 + j, r0 + j2);                                    // outward-facing winding
                b.Tri(sub, r0 + j, r1 + j2, r0 + j2); b.Tri(sub, r0 + j, r1 + j, r1 + j2);
                b.Tri(sub, tail, r1 + j2, r1 + j);
            }
        }

        // A sticky heap of rice: one soft lumpy mound (the grains stuck together) with clusters of grains pressed
        // into its surface, like real cooked rice. Far fewer separate pieces than a pile of loose grains, so it
        // stays bright instead of turning dark from hundreds of tiny self-shadowing grains, and is cheaper on Quest.
        static void RicePile(MB b, float radius, float height, int clusters, int seed)
        {
            var rnd = new System.Random(seed);
            float Rf() => (float)rnd.NextDouble();
            float len = 0.0068f, wid = 0.0028f;
            float nOff = seed * 0.37f % 50f;
            // Mound surface height at (x,z): dome with clumpy bumps (bigger lumps + small grain-sized bumps)
            float Hgt(float x, float z)
            {
                float d = Mathf.Sqrt(x * x + z * z) / radius;
                if (d >= 1f) return 0f;
                float dome = height * Mathf.Pow(1f - d * d, 0.55f);
                float lump = Mathf.PerlinNoise(x * 90f + nOff, z * 90f + nOff) - 0.5f;          // clumps ~1 cm
                float fine = Mathf.PerlinNoise(x * 380f + nOff * 2f, z * 380f + 7f) - 0.5f;     // grain-sized bumps
                return Mathf.Max(0.0006f, dome * (1f + lump * 0.45f) + fine * 0.0016f * (1f - d));
            }

            // 1) the stuck-together body: a disc grid lifted to the mound height (one smooth piece, no gaps)
            int rings = 14, seg = 36;
            int start = b.v.Count;
            b.v.Add(new Vector3(0, Hgt(0, 0), 0));
            for (int i = 1; i <= rings; i++)
            {
                float rr = radius * i / rings;
                for (int j = 0; j < seg; j++)
                {
                    float a = j * Mathf.PI * 2f / seg;
                    float wob = i == rings ? 1f + (Mathf.PerlinNoise(Mathf.Cos(a) * 3f + nOff, Mathf.Sin(a) * 3f) - 0.5f) * 0.18f : 1f;
                    float x = Mathf.Cos(a) * rr * wob, z = Mathf.Sin(a) * rr * wob;
                    b.v.Add(new Vector3(x, i == rings ? 0.0004f : Hgt(x, z), z));
                }
            }
            for (int j = 0; j < seg; j++) { int j2 = (j + 1) % seg; b.Tri(0, start, start + 1 + j2, start + 1 + j); }
            for (int i = 1; i < rings; i++)
                for (int j = 0; j < seg; j++)
                {
                    int j2 = (j + 1) % seg;
                    int a0 = start + 1 + (i - 1) * seg + j, a1 = start + 1 + (i - 1) * seg + j2;
                    int b0 = start + 1 + i * seg + j, b1 = start + 1 + i * seg + j2;
                    b.Tri(0, a0, a1, b1); b.Tri(0, a0, b1, b0);
                }

            // 2) clusters of grains half-sunk into the surface, lying roughly parallel (stuck in clumps)
            for (int k = 0; k < clusters; k++)
            {
                float f = Mathf.Sqrt((k + 0.5f) / clusters) * 0.93f;
                float ca = k * 2.39996f + Rf() * 0.8f;
                float cx = Mathf.Cos(ca) * f * radius, cz = Mathf.Sin(ca) * f * radius;
                float baseYaw = Rf() * 360f;
                int n = 3 + rnd.Next(4);
                for (int g = 0; g < n; g++)
                {
                    float ox = cx + (Rf() - 0.5f) * 0.007f, oz = cz + (Rf() - 0.5f) * 0.007f;
                    if (ox * ox + oz * oz > radius * radius * 0.92f) continue;
                    float e = 0.002f;
                    float hy = Hgt(ox, oz);
                    Vector3 nrm = new Vector3(Hgt(ox - e, oz) - Hgt(ox + e, oz), 2f * e, Hgt(ox, oz - e) - Hgt(ox, oz + e)).normalized;
                    var q = Quaternion.FromToRotation(Vector3.up, nrm) * Quaternion.Euler((Rf() - 0.5f) * 20f, baseYaw + (Rf() - 0.5f) * 50f, (Rf() - 0.5f) * 20f);
                    float sc = 0.85f + Rf() * 0.3f;
                    Grain(b, 0, new Vector3(ox, hy - wid * 0.3f * sc, oz), q, len * sc, wid * sc);
                }
            }
        }

        // Sliced food (irisan): a little scattered pile of thin cross-section slices.
        // chili = red wall rings, hollow middle with pale seeds; shallot/onion/garlic = rings with layered flesh.
        static void SlicePile(MB b, float R, float H, bool chili, int seed)
        {
            var rnd = new System.Random(seed);
            float Rf() => (float)rnd.NextDouble();
            int n = chili ? 16 : 11;
            float sliceR = chili ? R * 0.22f : R * 0.42f, th = chili ? 0.0022f : 0.0025f;
            for (int i = 0; i < n; i++)
            {
                float f = Mathf.Sqrt((i + 0.5f) / n);
                float a = i * 2.39996f + Rf();
                float d = f * (R - sliceR) * 0.95f;
                float r = sliceR * (0.75f + Rf() * 0.35f);
                var c = new Vector3(Mathf.Cos(a) * d, -H * 0.5f + th * 0.5f + (1f - f) * th * 2.2f + Rf() * 0.0008f, Mathf.Sin(a) * d);
                var q = Quaternion.Euler((Rf() - 0.5f) * 14f, Rf() * 360f, (Rf() - 0.5f) * 14f);
                const int seg = 18;
                if (chili)
                {
                    Annulus(b, 0, c, q, r * 0.68f, r, th, seg, 1f);                 // red wall
                    for (int s = 0; s < 3; s++)                                      // seeds clinging inside
                    {
                        float sa = Rf() * Mathf.PI * 2f, sd = r * (0.25f + Rf() * 0.3f);
                        Grain(b, 1, c + q * new Vector3(Mathf.Cos(sa) * sd, 0, Mathf.Sin(sa) * sd), q * Quaternion.Euler(0, Rf() * 360f, 90f), r * 0.32f, r * 0.2f);
                    }
                }
                else
                {
                    // rings of layers: thin skin-coloured lines between pale flesh
                    float[] edges = { 1f, 0.9f, 0.62f, 0.56f, 0.32f, 0.27f, 0f };
                    for (int e = 0; e < edges.Length - 1; e++)
                    {
                        int sub = e % 2 == 0 ? 0 : 1; // even = skin-coloured skin/layer line, odd = pale flesh
                        Annulus(b, sub, c, q, r * edges[e + 1], r * edges[e], th, seg, 0.92f + Rf() * 0.1f);
                    }
                }
            }
        }

        // Flat ring (or disc when inner = 0) with thickness: top, bottom and outer wall
        static void Annulus(MB b, int sub, Vector3 c, Quaternion q, float inner, float outer, float th, int seg, float squash)
        {
            float h = th * 0.5f;
            int start = b.v.Count;
            for (int j = 0; j < seg; j++)
            {
                float a = j * Mathf.PI * 2f / seg;
                float wob = 1f + 0.05f * Mathf.Sin(a * 3f + outer * 900f);
                Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a) * squash) * wob;
                b.v.Add(c + q * (dir * outer + Vector3.up * h));
                b.v.Add(c + q * (dir * inner + Vector3.up * h));
                b.v.Add(c + q * (dir * outer - Vector3.up * h));
                b.v.Add(c + q * (dir * inner - Vector3.up * h));
            }
            for (int j = 0; j < seg; j++)
            {
                int i0 = start + j * 4, i1 = start + ((j + 1) % seg) * 4;
                b.Tri(sub, i0, i1 + 1, i1); b.Tri(sub, i0, i0 + 1, i1 + 1);          // top
                b.Tri(sub, i0 + 2, i1 + 2, i1 + 3); b.Tri(sub, i0 + 2, i1 + 3, i0 + 3); // bottom
                b.Tri(sub, i0, i1, i1 + 2); b.Tri(sub, i0, i1 + 2, i0 + 2);           // outer wall
                if (inner > 1e-5f) { b.Tri(sub, i0 + 1, i1 + 3, i1 + 1); b.Tri(sub, i0 + 1, i0 + 3, i1 + 3); } // inner wall
            }
        }

        static Vector2[] Shift(Vector2[] p, float dy) { var o = new Vector2[p.Length]; for (int i = 0; i < p.Length; i++) o[i] = new Vector2(p[i].x, p[i].y + dy); return o; }

        // Main model. Centered on its bounds vertically (same pivot as the old primitives).
        public static Mesh Build(ItemDefinition def, out ContainerShape cs)
        {
            var b = new MB();
            cs = new ContainerShape();
            float R = Mathf.Max(0.005f, def.size.x * 0.5f), H = Mathf.Max(0.005f, def.size.y), D = Mathf.Max(0.005f, def.size.z);
            float y0 = -H * 0.5f, t = Wall;
            switch (def.shape)
            {
                case ItemShape.Bowl:
                    b.Lathe(0, Shift(new[] { P(0, 0), P(R * .5f, 0), P(R * .5f, 0), P(R * .82f, H * .3f), P(R, H), P(R, H), P(R - t, H), P(R - t, H),
                        P(R * .82f - t, H * .3f + t * .5f), P(R * .5f - t * .6f, t), P(0, t) }, y0), Seg, Vector3.zero);
                    cs = new ContainerShape { isContainer = true, floorY = y0 + t, rimY = y0 + H, floorRadius = R * .5f - t, rimRadius = R - t };
                    break;
                case ItemShape.Pan:
                {
                    H = Mathf.Max(H, 0.035f); y0 = -H * 0.5f;
                    b.Lathe(0, Shift(new[] { P(0, 0), P(R * .88f, 0), P(R * .88f, 0), P(R, H), P(R, H), P(R - t, H), P(R - t, H), P(R * .88f - t, t), P(R * .88f - t, t), P(0, t) }, y0), Seg, Vector3.zero);
                    float len = Mathf.Max(0.1f, R * 1.35f);
                    b.Box(1, new Vector3(R + len * 0.5f - 0.005f, y0 + H * 0.8f + len * 0.06f, 0), new Vector3(len, 0.012f, 0.026f), Quaternion.Euler(0, 0, 8f));
                    cs = new ContainerShape { isContainer = true, floorY = y0 + t, rimY = y0 + H, floorRadius = R * .88f - t, rimRadius = R - t };
                    break;
                }
                case ItemShape.Pot:
                case ItemShape.Cup:
                    b.Lathe(0, Shift(new[] { P(0, 0), P(R, 0), P(R, 0), P(R, H), P(R, H), P(R - t, H), P(R - t, H), P(R - t, t), P(R - t, t), P(0, t) }, y0), Seg, Vector3.zero);
                    if (def.shape == ItemShape.Pot)
                    {
                        b.Box(1, new Vector3(R + 0.018f, y0 + H * 0.85f, 0), new Vector3(0.04f, 0.012f, 0.05f), Quaternion.identity);
                        b.Box(1, new Vector3(-R - 0.018f, y0 + H * 0.85f, 0), new Vector3(0.04f, 0.012f, 0.05f), Quaternion.identity);
                    }
                    cs = new ContainerShape { isContainer = true, floorY = y0 + t, rimY = y0 + H, floorRadius = R - t, rimRadius = R - t };
                    break;
                case ItemShape.Plate:
                    H = Mathf.Max(H, 0.015f); y0 = -H * 0.5f;
                    b.Lathe(0, Shift(new[] { P(0, 0), P(R * .55f, 0), P(R * .55f, 0), P(R * .6f, H * .4f), P(R, H), P(R, H), P(R - .004f, H), P(R - .004f, H), P(R * .6f, H * .55f), P(0, H * .5f) }, y0), Seg, Vector3.zero);
                    cs = new ContainerShape { isContainer = true, floorY = y0 + H * .5f, rimY = y0 + H, floorRadius = R * .6f, rimRadius = R - .004f };
                    break;
                case ItemShape.Egg:
                    b.Lathe(0, Ellipsoid(R, H * 0.5f, 18, 0.18f), 24, Vector3.zero);
                    break;
                case ItemShape.Sphere:
                    b.Lathe(0, Ellipsoid(R, H * 0.5f, 14), 24, Vector3.zero);
                    break;
                case ItemShape.Blob:
                    b.Lathe(0, Ellipsoid(R, H * 0.5f, 12), 24, Vector3.zero, (a, y) => 0.8f + 0.35f * Mathf.PerlinNoise(Mathf.Cos(a) * 2f + 3f, Mathf.Sin(a) * 2f + y * 40f));
                    break;
                case ItemShape.Slices:
                {
                    string id = def.id != null ? def.id.ToLowerInvariant() : "";
                    bool chili = id.Contains("chili") || id.Contains("cabai") || id.Contains("cabe") || id.Contains("pepper");
                    SlicePile(b, R, H, chili, id.GetHashCode());
                    break;
                }
                case ItemShape.Shaker:
                {
                    float hb = H * 0.75f;
                    b.Lathe(0, Shift(new[] { P(0, 0), P(R, 0), P(R, 0), P(R, hb), P(R, hb), P(0, hb) }, y0), 24, Vector3.zero);
                    var cap = Ellipsoid(R * 1.02f, H - hb, 8);
                    var top = new List<Vector2>();
                    foreach (var p in cap) if (p.y >= 0) top.Add(new Vector2(p.x, p.y + y0 + hb));
                    top.Insert(0, new Vector2(0, y0 + hb)); top.Insert(1, new Vector2(R * 1.02f, y0 + hb));
                    b.Lathe(1, top.ToArray(), 24, Vector3.zero);
                    break;
                }
                case ItemShape.Whisk:
                {
                    float hh = H * 0.45f, hr = Mathf.Max(0.006f, R * 0.3f);
                    b.Lathe(1, Shift(new[] { P(0, 0), P(hr, 0), P(hr, 0), P(hr * 1.1f, hh), P(hr * 1.1f, hh), P(0, hh) }, y0), 16, Vector3.zero);
                    float lh = H - hh, lw = R;
                    for (int k = 0; k < 4; k++)
                    {
                        Quaternion q = Quaternion.Euler(0, k * 45f, 0);
                        Vector3 prev = Vector3.zero;
                        for (int i = 0; i <= 16; i++)
                        {
                            float a = i / 16f * Mathf.PI;
                            Vector3 p = q * new Vector3(Mathf.Cos(a) * lw * Mathf.Sin(a * 0.5f + 0.4f), y0 + hh + Mathf.Sin(a) * lh * 0.98f, 0);
                            p.y = y0 + hh + (1f - Mathf.Cos(a * 0.5f + 0f) * 0f) * 0f + Mathf.Sin(a * 0.5f) * lh;
                            p = q * new Vector3(Mathf.Sin(a) * lw, 0, 0) + new Vector3(0, y0 + hh + (1f - Mathf.Cos(a)) * 0.5f * lh, 0);
                            if (i > 0)
                            {
                                Vector3 d = p - prev;
                                b.Box(0, (p + prev) * 0.5f, new Vector3(0.0025f, d.magnitude + 0.002f, 0.0025f), Quaternion.FromToRotation(Vector3.up, d.normalized));
                            }
                            prev = p;
                        }
                    }
                    break;
                }
                case ItemShape.Stick:
                    b.Lathe(0, Ellipsoid(R, H * 0.5f, 10), 16, Vector3.zero);
                    break;
                case ItemShape.Knife:
                {
                    // Length = size.z, blade height = size.y. Handle (submesh 1) at -Z, blade (submesh 0) at +Z, edge at y = -H/2
                    float L = D, handleLen = Mathf.Min(L * 0.38f, 0.12f), bladeLen = L - handleLen;
                    float bladeZ0 = -L * 0.5f + handleLen;
                    b.Box(0, new Vector3(0, 0, bladeZ0 + bladeLen * 0.5f), new Vector3(0.0022f, H, bladeLen), Quaternion.identity);
                    // tapered tip
                    b.Box(0, new Vector3(0, H * 0.18f, L * 0.5f - 0.004f), new Vector3(0.0021f, H * 0.64f, 0.012f), Quaternion.Euler(-35f, 0, 0));
                    b.Box(1, new Vector3(0, H * 0.25f, -L * 0.5f + handleLen * 0.5f), new Vector3(Mathf.Max(0.016f, R * 0.8f), Mathf.Min(0.024f, H * 0.6f), handleLen), Quaternion.identity);
                    break;
                }
                case ItemShape.Paddle:
                {
                    // Flat oval head at the pivot (submesh 0), handle along +Z (submesh 1)
                    float headR = R, headT = Mathf.Max(0.004f, H * 0.35f);
                    int st = b.v.Count;
                    b.Lathe(0, Ellipsoid(headR, headT * 0.5f, 8), 24, Vector3.zero);
                    for (int i = st; i < b.v.Count; i++) { var p = b.v[i]; p.z *= 1.25f; p.y -= Mathf.Clamp01(1f - (p.x * p.x + p.z * p.z) / (headR * headR * 1.5f)) * headT * 0.6f; b.v[i] = p; } // slightly dished
                    float hl = Mathf.Max(0.05f, D - headR * 2.5f);
                    b.Box(1, new Vector3(0, headT * 0.3f + 0.004f, headR * 1.2f + hl * 0.5f), new Vector3(0.016f, 0.008f, hl), Quaternion.Euler(-6f, 0, 0));
                    break;
                }
                case ItemShape.Bulb:
                {
                    // Onion / garlic bulb, pointy top (submesh 1 = little root/tip)
                    b.Lathe(0, Ellipsoid(R, H * 0.5f, 18, 0.55f), 24, Vector3.zero, (a, y) => 1f + 0.04f * Mathf.Sin(a * 6f));
                    b.Lathe(1, new[] { P(0, H * 0.46f), P(R * 0.12f, H * 0.46f), P(R * 0.05f, H * 0.62f), P(0, H * 0.62f) }, 8, Vector3.zero);
                    break;
                }
                case ItemShape.Log:
                {
                    // Lying cylinder along local X (length = size.x, diameter = size.y). Submesh 1 = stem cap
                    float len = R * 2f, rr = H * 0.5f;
                    int st = b.v.Count;
                    b.Lathe(0, new[] { P(0, -len * 0.5f), P(rr * 0.35f, -len * 0.5f), P(rr * 0.8f, -len * 0.45f), P(rr, -len * 0.3f), P(rr, len * 0.35f), P(rr * 0.85f, len * 0.47f), P(0, len * 0.5f) }, 20, Vector3.zero);
                    b.Lathe(1, new[] { P(0, len * 0.49f), P(rr * 0.3f, len * 0.49f), P(rr * 0.12f, len * 0.5f + 0.012f), P(0, len * 0.5f + 0.012f) }, 8, Vector3.zero);
                    var q = Quaternion.Euler(0, 0, -90f);
                    for (int i = st; i < b.v.Count; i++) b.v[i] = q * b.v[i];
                    break;
                }
                default: // Cube, Board
                    b.Box(0, Vector3.zero, new Vector3(R * 2f, H, D), Quaternion.identity);
                    break;
            }
            return b.Mesh("Item_" + def.shape);
        }

        // Cooked food shown inside a pan / on a plate (submesh 1 = yolk etc.)
        public static Mesh BuildFood(FoodLook look, float radius)
        {
            var b = new MB();
            switch (look)
            {
                case FoodLook.FriedEgg:
                {
                    float r = radius * 0.75f;
                    b.Lathe(0, new[] { P(0, 0), P(r, 0), P(r, 0), P(r * 0.97f, 0.004f), P(r * 0.9f, 0.006f), P(0, 0.006f) }, 28, Vector3.zero,
                        (a, y) => 0.75f + 0.4f * Mathf.PerlinNoise(Mathf.Cos(a) * 1.6f + 5f, Mathf.Sin(a) * 1.6f + 5f));
                    var yolk = Ellipsoid(r * 0.32f, r * 0.2f, 8);
                    var top = new List<Vector2>(); foreach (var p in yolk) if (p.y >= 0) top.Add(new Vector2(p.x, p.y + 0.005f));
                    top.Insert(0, new Vector2(0, 0.005f)); top.Insert(1, new Vector2(r * 0.32f, 0.005f));
                    b.Lathe(1, top.ToArray(), 20, new Vector3(r * 0.1f, 0, r * 0.05f));
                    break;
                }
                case FoodLook.Omelette:
                {
                    float r = radius * 0.7f;
                    var prof = Ellipsoid(r * 0.45f, 0.014f, 10);
                    var mesh = new MB();
                    b.Lathe(0, Shift(prof, 0.014f), 24, Vector3.zero);
                    // stretch along X to a half-moon-ish shape
                    for (int i = 0; i < b.v.Count; i++) { var v = b.v[i]; v.x *= 2.0f; v.z *= 1.0f + 0.35f * Mathf.Clamp01(v.x / r); b.v[i] = v; }
                    break;
                }
                case FoodLook.Rice:
                {
                    // Sticky clumped rice: one lumpy mound + clusters of grains on its surface (pot floor > plate > centong)
                    float r = radius * 0.85f;
                    float h = Mathf.Clamp(radius * 0.4f, 0.012f, 0.035f);
                    int clusters = Mathf.Clamp(Mathf.RoundToInt(r * r * 9000f), 14, 110);
                    RicePile(b, r, h, clusters, 1234 + Mathf.RoundToInt(radius * 1000f));
                    b.upNormalBias = 0.35f;
                    break;
                }
                default:
                    b.Lathe(0, Shift(Ellipsoid(radius * 0.6f, 0.015f, 10), 0.015f), 24, Vector3.zero, (a, y) => 0.75f + 0.4f * Mathf.PerlinNoise(Mathf.Cos(a) * 2f + 9f, Mathf.Sin(a) * 2f));
                    break;
            }
            return b.Mesh("Food_" + look);
        }

        // Real (non-trigger) colliders under a child "Solids". Containers get a floor + slanted wall ring,
        // so pans/bowls are actually hollow and fluids stay inside.
        public static void AddColliders(GameObject root, ItemDefinition def, ContainerShape cs, PhysicsMaterial mat)
        {
            var old = root.transform.Find("Solids");
            if (old != null)
            {
                // Remove now (not at end of frame) and drop it from cached grab collider lists straight away
                old.SetParent(null, false);
                Object.DestroyImmediate(old.gameObject);
                ColliderCacheGuard.PruneNow(root);
            }
            var solids = new GameObject("Solids");
            solids.layer = root.layer;
            solids.transform.SetParent(root.transform, false);
            float R = Mathf.Max(0.005f, def.size.x * 0.5f), H = Mathf.Max(0.005f, def.size.y), D = Mathf.Max(0.005f, def.size.z);
            if (def.shape == ItemShape.Pan) H = Mathf.Max(H, 0.035f);
            if (def.shape == ItemShape.Plate) H = Mathf.Max(H, 0.015f);

            GameObject Part(string n, Vector3 pos, Quaternion rot)
            {
                var g = new GameObject(n); g.layer = root.layer;
                g.transform.SetParent(solids.transform, false);
                g.transform.localPosition = pos; g.transform.localRotation = rot;
                return g;
            }
            void Box(string n, Vector3 pos, Quaternion rot, Vector3 size)
            {
                var c = Part(n, pos, rot).AddComponent<BoxCollider>(); c.size = size; c.sharedMaterial = mat;
            }

            if (cs.isContainer)
            {
                float fy = cs.floorY, thick = 0.012f;
                float fr = cs.floorRadius + Wall;
                for (int k = 0; k < 2; k++)
                    Box("Floor" + k, new Vector3(0, fy - thick * 0.5f, 0), Quaternion.Euler(0, k * 45f, 0), new Vector3(fr * 1.85f, thick, fr * 1.85f));
                const int N = 14;
                for (int k = 0; k < N; k++)
                {
                    float a = (k + 0.5f) / N * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Vector3 p0 = dir * (cs.floorRadius + Wall * 0.5f) + Vector3.up * fy;
                    Vector3 p1 = dir * (cs.rimRadius + Wall * 0.5f) + Vector3.up * (cs.rimY + 0.004f);
                    Vector3 along = p1 - p0;
                    Vector3 tangent = Vector3.Cross(Vector3.up, dir);
                    float width = 2f * Mathf.PI * (cs.rimRadius + Wall) / N * 1.08f;
                    Box("Wall" + k, (p0 + p1) * 0.5f, Quaternion.LookRotation(tangent, along.normalized), new Vector3(0.008f, along.magnitude + 0.006f, width));
                }
                if (def.shape == ItemShape.Pan)
                {
                    float len = Mathf.Max(0.1f, R * 1.35f), y0 = -H * 0.5f;
                    Box("Handle", new Vector3(R + len * 0.5f - 0.005f, y0 + H * 0.8f + len * 0.06f, 0), Quaternion.Euler(0, 0, 8f), new Vector3(len, 0.016f, 0.03f));
                }
                return;
            }

            switch (def.shape)
            {
                case ItemShape.Egg:
                case ItemShape.Stick:
                case ItemShape.Whisk:
                {
                    var c = Part("Capsule", Vector3.zero, Quaternion.identity).AddComponent<CapsuleCollider>();
                    c.direction = 1; c.height = H; c.radius = def.shape == ItemShape.Whisk ? Mathf.Max(0.012f, R * 0.6f) : R; c.sharedMaterial = mat;
                    break;
                }
                case ItemShape.Sphere:
                {
                    var c = Part("Sphere", Vector3.zero, Quaternion.identity).AddComponent<SphereCollider>();
                    c.radius = (R + H * 0.5f) * 0.5f; c.sharedMaterial = mat;
                    break;
                }
                case ItemShape.Blob:
                    Box("Box", Vector3.zero, Quaternion.identity, new Vector3(R * 1.7f, H * 0.9f, R * 1.7f));
                    break;
                case ItemShape.Slices:
                    Box("Box", new Vector3(0, -H * 0.25f, 0), Quaternion.identity, new Vector3(R * 1.8f, H * 0.5f, R * 1.8f));
                    break;
                case ItemShape.Knife:
                {
                    float handleLen = Mathf.Min(D * 0.38f, 0.12f);
                    Box("Blade", new Vector3(0, 0, -D * 0.5f + handleLen + (D - handleLen) * 0.5f), Quaternion.identity, new Vector3(0.006f, H, D - handleLen));
                    Box("Handle", new Vector3(0, H * 0.25f, -D * 0.5f + handleLen * 0.5f), Quaternion.identity, new Vector3(0.022f, 0.026f, handleLen));
                    break;
                }
                case ItemShape.Paddle:
                    Box("Head", Vector3.zero, Quaternion.identity, new Vector3(R * 2f, Mathf.Max(0.008f, H * 0.4f), R * 2.5f));
                    Box("Handle", new Vector3(0, 0.006f, R * 1.2f + Mathf.Max(0.05f, D - R * 2.5f) * 0.5f), Quaternion.identity, new Vector3(0.018f, 0.01f, Mathf.Max(0.05f, D - R * 2.5f)));
                    break;
                case ItemShape.Bulb:
                {
                    var c = Part("Sphere", Vector3.zero, Quaternion.identity).AddComponent<SphereCollider>();
                    c.radius = Mathf.Min(R, H * 0.5f); c.sharedMaterial = mat;
                    break;
                }
                case ItemShape.Log:
                {
                    var c = Part("Capsule", Vector3.zero, Quaternion.identity).AddComponent<CapsuleCollider>();
                    c.direction = 0; c.height = R * 2f; c.radius = H * 0.5f; c.sharedMaterial = mat;
                    break;
                }
                case ItemShape.Shaker:
                    Box("Box", Vector3.zero, Quaternion.identity, new Vector3(R * 2f, H, R * 2f));
                    break;
                default:
                    Box("Box", Vector3.zero, Quaternion.identity, new Vector3(R * 2f, H, D));
                    break;
            }
        }
    }
}
