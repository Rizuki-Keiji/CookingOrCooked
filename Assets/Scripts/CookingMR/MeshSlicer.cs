using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Real-time mesh slicing: cuts a mesh in two along a plane and closes both halves with a cap (the cut face).
    // Keeps positions, normals and UVs of every submesh; the cap goes into one extra submesh (last index).
    // Caps are filled as a fan around the centre of the cut outline, which is exact for convex food
    // (onion, garlic, chili, carrot, cucumber...). Very concave custom models may get small cap artefacts.
    public static class MeshSlicer
    {
        public class Result { public Mesh positive, negative; public Vector3 capCenter; }

        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int>[] subs;
            public Builder(int subCount) { subs = new List<int>[subCount]; for (int i = 0; i < subCount; i++) subs[i] = new List<int>(); }
            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); n.Add(na); n.Add(nb); n.Add(nc); uv.Add(ua); uv.Add(ub); uv.Add(uc);
                subs[sub].Add(i); subs[sub].Add(i + 1); subs[sub].Add(i + 2);
            }
            public int TriCount { get { int c = 0; foreach (var s in subs) c += s.Count; return c / 3; } }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv);
                m.subMeshCount = subs.Length;
                for (int i = 0; i < subs.Length; i++) m.SetTriangles(subs[i], i);
                m.RecalculateBounds();
                return m;
            }
        }

        // plane is in the mesh's local space. 'capSubmesh' = index of the cap submesh in the output
        // (mesh.subMeshCount if the source has no cap submesh yet). Returns null if the plane misses the mesh.
        public static Result Slice(Mesh mesh, Plane plane, int capSubmesh)
        {
            if (mesh == null) return null;
            var verts = mesh.vertices; var norms = mesh.normals; var uvs = mesh.uv;
            bool hasN = norms != null && norms.Length == verts.Length, hasUV = uvs != null && uvs.Length == verts.Length;
            int subCount = Mathf.Max(mesh.subMeshCount, capSubmesh + 1);
            var pos = new Builder(subCount); var neg = new Builder(subCount);
            var cutPoints = new List<Vector3>();
            float[] dist = new float[verts.Length];
            int above = 0, below = 0;
            for (int i = 0; i < verts.Length; i++)
            {
                dist[i] = plane.GetDistanceToPoint(verts[i]);
                if (dist[i] > 1e-5f) above++; else if (dist[i] < -1e-5f) below++;
            }
            if (above == 0 || below == 0) return null;

            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tris = mesh.GetTriangles(sm);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    int[] id = { i0, i1, i2 };
                    Vector3[] p = { verts[i0], verts[i1], verts[i2] };
                    Vector3[] nn = { hasN ? norms[i0] : Vector3.up, hasN ? norms[i1] : Vector3.up, hasN ? norms[i2] : Vector3.up };
                    Vector2[] uu = { hasUV ? uvs[i0] : Vector2.zero, hasUV ? uvs[i1] : Vector2.zero, hasUV ? uvs[i2] : Vector2.zero };
                    float[] dd = { dist[i0], dist[i1], dist[i2] };
                    bool s0 = dd[0] >= 0, s1 = dd[1] >= 0, s2 = dd[2] >= 0;
                    if (s0 == s1 && s1 == s2)
                    {
                        (s0 ? pos : neg).Tri(sm, p[0], p[1], p[2], nn[0], nn[1], nn[2], uu[0], uu[1], uu[2]);
                        continue;
                    }
                    // Rotate so that vertex 'a' is the lone one on its side
                    int lone = s0 == s1 ? 2 : s0 == s2 ? 1 : 0;
                    int a = lone, b = (lone + 1) % 3, c = (lone + 2) % 3;
                    float tab = dd[a] / (dd[a] - dd[b]), tac = dd[a] / (dd[a] - dd[c]);
                    Vector3 pab = Vector3.Lerp(p[a], p[b], tab), pac = Vector3.Lerp(p[a], p[c], tac);
                    Vector3 nab = Vector3.Lerp(nn[a], nn[b], tab).normalized, nac = Vector3.Lerp(nn[a], nn[c], tac).normalized;
                    Vector2 uab = Vector2.Lerp(uu[a], uu[b], tab), uac = Vector2.Lerp(uu[a], uu[c], tac);
                    var loneSide = dd[a] >= 0 ? pos : neg;
                    var pairSide = dd[a] >= 0 ? neg : pos;
                    loneSide.Tri(sm, p[a], pab, pac, nn[a], nab, nac, uu[a], uab, uac);
                    pairSide.Tri(sm, pab, p[b], p[c], nab, nn[b], nn[c], uab, uu[b], uu[c]);
                    pairSide.Tri(sm, pab, p[c], pac, nab, nn[c], nac, uab, uu[c], uac);
                    cutPoints.Add(pab); cutPoints.Add(pac);
                }
            }
            if (pos.TriCount == 0 || neg.TriCount == 0 || cutPoints.Count < 3) return null;

            // Cap: sort the outline around its centre in the plane and fan-fill
            Vector3 center = Vector3.zero;
            foreach (var cp in cutPoints) center += cp;
            center /= cutPoints.Count;
            Vector3 nrm = plane.normal;
            Vector3 u = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 w = Vector3.Cross(nrm, u);
            var ring = new List<KeyValuePair<float, Vector3>>(cutPoints.Count);
            foreach (var cp in cutPoints)
            {
                Vector3 r = cp - center;
                ring.Add(new KeyValuePair<float, Vector3>(Mathf.Atan2(Vector3.Dot(r, w), Vector3.Dot(r, u)), cp));
            }
            ring.Sort((x, y) => x.Key.CompareTo(y.Key));
            float scaleUV = 1f / Mathf.Max(0.01f, mesh.bounds.extents.magnitude * 2f);
            for (int i = 0; i < ring.Count; i++)
            {
                Vector3 p1 = ring[i].Value, p2 = ring[(i + 1) % ring.Count].Value;
                if ((p1 - p2).sqrMagnitude < 1e-12f) continue;
                Vector2 c0 = PlanarUV(center, center, u, w, scaleUV), c1 = PlanarUV(p1, center, u, w, scaleUV), c2 = PlanarUV(p2, center, u, w, scaleUV);
                // Positive half: cap faces -normal. Negative half: cap faces +normal.
                AddCap(pos, capSubmesh, center, p1, p2, -nrm, c0, c1, c2);
                AddCap(neg, capSubmesh, center, p1, p2, nrm, c0, c1, c2);
            }
            return new Result { positive = pos.ToMesh(mesh.name + "+"), negative = neg.ToMesh(mesh.name + "-"), capCenter = center };
        }

        static Vector2 PlanarUV(Vector3 p, Vector3 c, Vector3 u, Vector3 w, float s) => new Vector2(0.5f + Vector3.Dot(p - c, u) * s, 0.5f + Vector3.Dot(p - c, w) * s);

        static void AddCap(Builder b, int sub, Vector3 c, Vector3 p1, Vector3 p2, Vector3 faceN, Vector2 u0, Vector2 u1, Vector2 u2)
        {
            Vector3 triN = Vector3.Cross(p1 - c, p2 - c);
            if (Vector3.Dot(triN, faceN) >= 0) b.Tri(sub, c, p1, p2, faceN, faceN, faceN, u0, u1, u2);
            else b.Tri(sub, c, p2, p1, faceN, faceN, faceN, u0, u2, u1);
        }
    }
}
