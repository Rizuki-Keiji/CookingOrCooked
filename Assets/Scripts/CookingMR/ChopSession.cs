using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Chopping with a real knife: the food's mesh is really sliced along the blade every time the knife goes
    // down through it (on the cutting board). Piece thickness and parallel cuts give the score + accuracy %.
    // Fingers of the other hand near the blade count as a mistake (knife safety). Bad cuts are NOT mistakes,
    // they only lower the score.
    // Knife convention (code-made 'Knife' shape and custom models): blade along local +Z, edge pointing down (-Y),
    // flat sides facing +/-X. Custom food models need Read/Write enabled on their mesh import settings.
    public class ChopSession
    {
        class Piece
        {
            public GameObject go; public MeshFilter mf; public MeshRenderer mr;
            public bool armed;
            public Matrix4x4 rest = Matrix4x4.identity; // mesh space -> food space before the slice toppled over (for scoring)
            public readonly List<Vector4> planes = new List<Vector4>(); // food-local cut planes (normal xyz, distance w)
        }

        public int Cuts { get; private set; }
        public int SafetyViolations { get; private set; }
        public bool OnSurface { get; private set; } = true;
        public bool FingersClose { get; private set; }

        // Tuning
        public float safetyDistance = 0.03f;   // fingertip closer than this to the blade = mistake
        public float warnDistance = 0.06f;     // closer than this = warning
        public float safetyCooldown = 2.5f;
        public float maxBladeTilt = 50f;       // blade must be roughly upright (edge down)

        CookingItem knife, food;
        RecipeDefinition recipe;
        GameObject container;
        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Vector3> cutNormals = new List<Vector3>(); // food-local
        Material[] mats; MaterialPropertyBlock[] blocks; int capSub;
        Vector3 prevMid, simAxis;
        float lastSafety = -99f, lastWarn = -99f, lastSurfaceMsg = -99f;
        bool first = true;

        // Real slicing: a thin slice that comes off falls over onto its cut face, away from the knife, and the blade
        // pushes the halves apart. Animated here (no rigidbodies: dozens of tiny physics pieces would jitter on Quest).
        class Topple { public Piece p; public Vector3 pivot, axis; public float done, target, vel; }
        readonly List<Topple> topples = new List<Topple>();
        public float sliceTopple = 2.6f;      // a piece thinner than this x the target cut size falls over
        public float bladePush = 0.004f;      // how far (m) the blade pushes a cut slice away from the rest

        public bool Begin(CookingItem knifeItem, CookingItem foodItem, RecipeDefinition r)
        {
            knife = knifeItem; food = foodItem; recipe = r;
            var instances = new List<CombineInstance>();
            var matList = new List<Material>(); var blockList = new List<MaterialPropertyBlock>();
            Matrix4x4 toFood = food.transform.worldToLocalMatrix;
            foreach (var mf in food.GetComponentsInChildren<MeshFilter>())
            {
                var rend = mf.GetComponent<MeshRenderer>();
                if (rend == null || !rend.enabled || mf.sharedMesh == null || mf.GetComponent<TMP_Text>() != null) continue;
                if (!mf.sharedMesh.isReadable) { Debug.LogWarning($"[CookingMR] '{mf.sharedMesh.name}' can't be sliced: enable Read/Write in its import settings."); continue; }
                var sm = rend.sharedMaterials;
                for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
                {
                    instances.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = i, transform = toFood * mf.transform.localToWorldMatrix });
                    matList.Add(sm.Length > 0 ? sm[Mathf.Min(i, sm.Length - 1)] : null);
                    var b = new MaterialPropertyBlock(); rend.GetPropertyBlock(b, Mathf.Min(i, Mathf.Max(0, sm.Length - 1))); blockList.Add(b);
                }
                hidden.Add(rend);
            }
            if (instances.Count == 0) return false;

            var combined = new Mesh { name = "Chop_" + food.Id };
            combined.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            combined.CombineMeshes(instances.ToArray(), false, true);
            capSub = instances.Count;
            Color inside = food.Definition != null ? food.Definition.foodColor : new Color(0.95f, 0.9f, 0.85f);
            if (food.Definition != null && food.Definition.food == FoodLook.None && inside == Color.white) inside = Color.Lerp(food.Definition.color, Color.white, 0.55f);
            var capBlock = new MaterialPropertyBlock();
            capBlock.SetColor("_BaseColor", inside); capBlock.SetColor("_Color", inside);
            capBlock.SetFloat("_Smoothness", 0.65f); capBlock.SetFloat("_Glossiness", 0.65f); capBlock.SetFloat("_Metallic", 0f);
            matList.Add(matList[0]); blockList.Add(capBlock);
            mats = matList.ToArray(); blocks = blockList.ToArray();

            foreach (var h in hidden) h.enabled = false;
            container = new GameObject("ChopPieces");
            container.layer = food.gameObject.layer;
            container.transform.SetParent(food.transform, false);
            var p0 = MakePiece(combined, Vector3.zero);

            var size = combined.bounds.size;
            simAxis = size.x >= size.z ? Vector3.right : Vector3.forward;
            first = true;
            return p0 != null;
        }

        Piece MakePiece(Mesh m, Vector3 localPos, Quaternion? localRot = null)
        {
            var go = new GameObject("Piece");
            go.layer = container.layer;
            go.transform.SetParent(container.transform, false);
            go.transform.localPosition = localPos;
            if (localRot.HasValue) go.transform.localRotation = localRot.Value;
            var p = new Piece { go = go, mf = go.AddComponent<MeshFilter>(), mr = go.AddComponent<MeshRenderer>() };
            p.mf.sharedMesh = m;
            var use = new Material[m.subMeshCount];
            for (int i = 0; i < use.Length; i++) use[i] = mats[Mathf.Min(i, mats.Length - 1)];
            p.mr.sharedMaterials = use;
            for (int i = 0; i < use.Length; i++) p.mr.SetPropertyBlock(blocks[Mathf.Min(i, blocks.Length - 1)], i);
            pieces.Add(p);
            return p;
        }

        // ---------------- Knife ----------------
        float HandleLen => Mathf.Min(knife.Definition.size.z * 0.38f, 0.12f);
        void Blade(out Vector3 a, out Vector3 b)
        {
            var def = knife.Definition; float L = def.size.z, H = def.size.y;
            a = knife.transform.TransformPoint(new Vector3(0, -H * 0.5f, -L * 0.5f + HandleLen));
            b = knife.transform.TransformPoint(new Vector3(0, -H * 0.5f, L * 0.5f));
        }
        Vector3 HandlePoint => knife.transform.TransformPoint(new Vector3(0, 0, -knife.Definition.size.z * 0.5f + HandleLen * 0.5f));

        static float DistToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
            return Vector3.Distance(p, a + ab * t);
        }
        static float DistToSegmentXZ(Vector3 p, Vector3 a, Vector3 b)
        { p.y = 0; a.y = 0; b.y = 0; return DistToSegment(p, a, b); }

        // Returns true when the knife is doing something visible this frame (for the progress ring)
        public bool Update(float dt, bool simPress)
        {
            if (knife == null || food == null || container == null) return false;
            Blade(out Vector3 a, out Vector3 b);
            Vector3 mid = (a + b) * 0.5f;
            if (first) { prevMid = mid; first = false; }
            Vector3 vel = (mid - prevMid) / Mathf.Max(dt, 1e-4f);
            prevMid = mid;
            var mm = MissionManager.Instance;

            OnSurface = CheckSurface();
            Bounds all = AllBounds();
            CheckSafety(a, b, all, mm);

            bool live = false;
            bool upright = Vector3.Angle(knife.transform.up, Vector3.up) < maxBladeTilt;
            if (OnSurface && upright)
            {
                Vector3 n = knife.transform.right;
                foreach (var p in pieces.ToArray())
                {
                    if (p.go == null) continue;
                    Bounds wb = p.mr.bounds;
                    float reach = Mathf.Max(wb.extents.x, wb.extents.z) + 0.004f;
                    bool over = DistToSegmentXZ(wb.center, a, b) < reach;
                    if (mid.y > wb.max.y + 0.003f) { p.armed = over; continue; }
                    if (!over) { p.armed = false; continue; }
                    if (p.armed && mid.y < wb.min.y + wb.size.y * 0.3f && vel.y < -0.02f)
                    {
                        p.armed = false;
                        Vector3 cutPoint = new Vector3(mid.x, wb.center.y, mid.z);
                        // project the cut point onto the blade line closest to the piece
                        Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(wb.center - a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
                        cutPoint = a + ab * t; cutPoint.y = wb.center.y;
                        if (Cut(p, cutPoint, n)) live = true;
                    }
                }
                if (vel.y < -0.1f && all.SqrDistance(mid) < 0.01f) live = true;
            }
            else if (!OnSurface && all.SqrDistance(mid) < 0.004f && Time.time - lastSurfaceMsg > 3f && mm != null && mm.Hud != null)
            {
                lastSurfaceMsg = Time.time;
                var surf = CookingManager.Instance != null ? CookingManager.Instance.GetItem(recipe.requiredSurface) : null;
                mm.Hud.Flash($"Put the {food.DisplayName} on the {(surf != null ? surf.displayName : recipe.requiredSurface)} before cutting", new Color(1f, 0.75f, 0.35f), 3f);
            }

            if (simPress) { if (SimCut()) live = true; }
            StepTopples(dt);
            return live;
        }

        bool CheckSurface()
        {
            if (string.IsNullOrEmpty(recipe.requiredSurface) || CookingManager.Instance == null) return true;
            foreach (var s in CookingManager.Instance.LiveItems)
            {
                if (s == null || s.Id != recipe.requiredSurface) continue;
                Vector3 d = food.transform.position - s.transform.position;
                float half = Mathf.Max(s.Definition.size.x, s.Definition.size.z) * 0.6f;
                if (new Vector2(d.x, d.z).magnitude < half && d.y > -0.02f && d.y < 0.15f) return true;
            }
            return false;
        }

        void CheckSafety(Vector3 a, Vector3 b, Bounds food, MissionManager mm)
        {
            FingersClose = false;
            var hands = HandTouchInput.Instance;
            if (hands == null || food.SqrDistance((a + b) * 0.5f) > 0.12f * 0.12f) return;
            bool lOk = hands.TryGetPalm(true, out Pose lp), rOk = hands.TryGetPalm(false, out Pose rp);
            if (!lOk || !rOk) return; // need both hands to know which one is the guiding hand
            Vector3 hp = HandlePoint;
            bool knifeLeft = Vector3.Distance(lp.position, hp) < Vector3.Distance(rp.position, hp);
            float min = float.MaxValue;
            foreach (var p in hands.HandPoints(!knifeLeft)) min = Mathf.Min(min, DistToSegment(p, a, b));
            if (min < warnDistance) FingersClose = true;
            if (mm == null) return;
            if (min < safetyDistance && Time.time - lastSafety > safetyCooldown)
            {
                lastSafety = Time.time;
                SafetyViolations++;
                mm.ReportMistake("Fingers too close to the knife! Curl your fingertips in (claw grip) and keep them behind the blade");
            }
            else if (min < warnDistance && Time.time - lastWarn > 2f && Time.time - lastSafety > safetyCooldown && mm.Hud != null)
            {
                lastWarn = Time.time;
                mm.Hud.Flash("Careful: fingers near the blade", new Color(1f, 0.6f, 0.3f), 1.5f);
            }
        }

        Bounds AllBounds()
        {
            Bounds bb = new Bounds(food.transform.position, Vector3.zero); bool f = true;
            foreach (var p in pieces) { if (p.go == null) continue; if (f) { bb = p.mr.bounds; f = false; } else bb.Encapsulate(p.mr.bounds); }
            return bb;
        }

        bool Cut(Piece p, Vector3 worldPoint, Vector3 worldNormal)
        {
            var t = p.go.transform;
            var plane = new Plane(t.InverseTransformDirection(worldNormal).normalized, t.InverseTransformPoint(worldPoint));
            foreach (var tp in topples) if (tp.p == p) { FinishTopple(tp); }
            topples.RemoveAll(tp => tp.p == p);
            var res = MeshSlicer.Slice(p.mf.sharedMesh, plane, capSub);
            if (res == null) return false;

            // planes/normals for scoring live in the piece's REST frame (as if nothing had fallen over)
            Vector3 fn = p.rest.MultiplyVector(plane.normal).normalized;
            Vector3 fp = p.rest.MultiplyPoint3x4(t.InverseTransformPoint(worldPoint));
            var fplane = new Vector4(fn.x, fn.y, fn.z, -Vector3.Dot(fn, fp));
            Vector3 cn = container.transform.InverseTransformDirection(worldNormal).normalized;
            Vector3 lp = t.localPosition; Quaternion lr = t.localRotation;
            var pa = MakePiece(res.positive, lp + cn * 0.0012f, lr);
            var pb = MakePiece(res.negative, lp - cn * 0.0012f, lr);
            pa.rest = p.rest; pb.rest = p.rest;
            pa.planes.AddRange(p.planes); pa.planes.Add(fplane);
            pb.planes.AddRange(p.planes); pb.planes.Add(fplane);
            pieces.Remove(p);
            SeparateSlices(pa, pb, worldNormal);
            Object.Destroy(p.mf.sharedMesh);
            Object.Destroy(p.go);

            if (cutNormals.Count > 0 && Vector3.Dot(cutNormals[0], fn) < 0) fn = -fn;
            cutNormals.Add(fn);
            Cuts++;
            CookingAudio.Play(Sfx.Crack, worldPoint, 0.6f);
            return true;
        }

        // Thickness of a piece across the cut (world normal), from its actual vertices
        static float Thickness(Piece p, Vector3 worldN, out Vector3 worldCenter)
        {
            var verts = p.mf.sharedMesh.vertices; var m = p.go.transform.localToWorldMatrix;
            float mn = float.MaxValue, mx = float.MinValue; Vector3 c = Vector3.zero;
            for (int i = 0; i < verts.Length; i++) { Vector3 w = m.MultiplyPoint3x4(verts[i]); c += w; float d = Vector3.Dot(w, worldN); if (d < mn) mn = d; if (d > mx) mx = d; }
            worldCenter = verts.Length > 0 ? c / verts.Length : p.go.transform.position;
            return Mathf.Max(0f, mx - mn);
        }

        void SeparateSlices(Piece a, Piece b, Vector3 worldN)
        {
            float ta = Thickness(a, worldN, out Vector3 ca), tb = Thickness(b, worldN, out Vector3 cb);
            float thin = Mathf.Max(0.004f, recipe.cutSize * sliceTopple);
            // the thinner side is the slice that came off; the blade wedges it away from the rest
            bool aSlice = ta <= tb;
            Piece slice = aSlice ? a : b, rest = aSlice ? b : a;
            float tSlice = aSlice ? ta : tb, tRest = aSlice ? tb : ta;
            Vector3 away = Vector3.ProjectOnPlane((aSlice ? ca - cb : cb - ca), Vector3.up);
            if (away.sqrMagnitude < 1e-10f) away = Vector3.ProjectOnPlane(aSlice ? worldN : -worldN, Vector3.up);
            away.Normalize();
            slice.go.transform.position += away * bladePush;
            if (tSlice < thin) StartTopple(slice, away);
            // last cut: both halves thin -> the other one falls the other way
            if (tRest < thin) StartTopple(rest, -away);
        }

        void StartTopple(Piece p, Vector3 dir)
        {
            Bounds wb = p.mr.bounds;
            float reach = Mathf.Abs(dir.x) * wb.extents.x + Mathf.Abs(dir.z) * wb.extents.z;
            Vector3 pivot = wb.center + dir * reach; pivot.y = wb.min.y;
            float h = wb.size.y, w = reach * 2f;
            // tall thin slice falls flat onto its cut face; a squat piece only tips a bit
            float target = h > w * 1.2f ? Random.Range(82f, 90f) : Mathf.Lerp(0f, 70f, Mathf.InverseLerp(w * 0.6f, w * 1.2f, h));
            if (target < 3f) return;
            topples.Add(new Topple { p = p, pivot = pivot, axis = Vector3.Cross(Vector3.up, dir).normalized, target = target, vel = 40f });
        }

        void StepTopples(float dt)
        {
            for (int i = topples.Count - 1; i >= 0; i--)
            {
                var tp = topples[i];
                if (tp.p.go == null) { topples.RemoveAt(i); continue; }
                // falls like a hinged plank: accelerates as it leans over, small bounce when it lands
                tp.vel += (900f + tp.done * 40f) * dt;
                float step = tp.vel * dt;
                if (tp.done + step >= tp.target)
                {
                    step = tp.target - tp.done;
                    tp.p.go.transform.RotateAround(tp.pivot, tp.axis, step);
                    tp.done = tp.target;
                    CookingAudio.Play(Sfx.Crack, tp.pivot, 0.12f);
                    topples.RemoveAt(i);
                    continue;
                }
                tp.p.go.transform.RotateAround(tp.pivot, tp.axis, step);
                tp.done += step;
            }
        }

        void FinishTopple(Topple tp)
        {
            if (tp.p.go != null && tp.done < tp.target) tp.p.go.transform.RotateAround(tp.pivot, tp.axis, tp.target - tp.done);
            tp.done = tp.target;
        }

        // Editor / simulator: one cut at roughly the target thickness from the end of the biggest piece
        bool SimCut()
        {
            Piece best = null; float bestLen = 0f, bestMax = 0f;
            foreach (var p in pieces)
            {
                if (p.go == null) continue;
                Extent(p, simAxis, out float mn, out float mx);
                if (mx - mn > bestLen) { bestLen = mx - mn; best = p; bestMax = mx; }
            }
            float target = Mathf.Max(0.002f, recipe.cutSize);
            if (best == null || bestLen < target * 1.3f) return false;
            float at = bestMax - target * Random.Range(0.8f, 1.2f);
            Vector3 c = food.transform.InverseTransformPoint(best.mr.bounds.center);
            Vector3 local = Vector3.Scale(c, Vector3.one - simAxis) + simAxis * at;
            Vector3 n = Quaternion.Euler(0, Random.Range(-4f, 4f), 0) * simAxis;
            return Cut(best, food.transform.TransformPoint(local), food.transform.TransformDirection(n));
        }

        // Min/max of a piece's vertices along a food-local axis
        void Extent(Piece p, Vector3 axis, out float mn, out float mx)
        {
            mn = float.MaxValue; mx = float.MinValue;
            var verts = p.mf.sharedMesh.vertices;
            Matrix4x4 m = p.rest; // rest frame: a slice that fell over still measures its real thickness
            for (int i = 0; i < verts.Length; i++) { float d = Vector3.Dot(m.MultiplyPoint3x4(verts[i]), axis); if (d < mn) mn = d; if (d > mx) mx = d; }
        }

        // accuracy 0..100, points, and a one-line summary
        public void Score(out float accuracy, out int points, out string detail)
        {
            float target = Mathf.Max(0.001f, recipe.cutSize);
            if (cutNormals.Count == 0) { accuracy = 0; points = 0; detail = "no cuts"; return; }
            Vector3 N = Vector3.zero; foreach (var n in cutNormals) N += n; N.Normalize();

            float sum = 0f, tSum = 0f, tMin = float.MaxValue, tMax = 0f; int count = 0;
            foreach (var p in pieces)
            {
                if (p.go == null || p.planes.Count < 2) continue; // end pieces (only one cut face) aren't scored
                Extent(p, N, out float mn, out float mx);
                float th = mx - mn;
                float sizeAcc = Mathf.Clamp01(1f - Mathf.Abs(th - target) / target);
                float worst = 0f;
                for (int i = 0; i < p.planes.Count; i++)
                    for (int j = i + 1; j < p.planes.Count; j++)
                    {
                        Vector3 a = p.planes[i], b = p.planes[j];
                        worst = Mathf.Max(worst, Vector3.Angle(a, b) > 90f ? 180f - Vector3.Angle(a, b) : Vector3.Angle(a, b));
                    }
                float shapeAcc = Mathf.Clamp01(1f - worst / 15f); // 15 degrees off-parallel = wedge, not a slice
                sum += 0.75f * sizeAcc + 0.25f * shapeAcc;
                tSum += th; tMin = Mathf.Min(tMin, th); tMax = Mathf.Max(tMax, th); count++;
            }
            if (count == 0)
            {
                // One cut only: judge the smaller end piece
                float th = float.MaxValue;
                foreach (var p in pieces) { if (p.go == null) continue; Extent(p, N, out float mn, out float mx); th = Mathf.Min(th, mx - mn); }
                sum = Mathf.Clamp01(1f - Mathf.Abs(th - target) / target); tSum = th; tMin = tMax = th; count = 1;
            }
            accuracy = sum / count * 100f;
            float avg = tSum / count;
            points = Mathf.Max(0, Mathf.RoundToInt(accuracy * Cuts) - 50 * SafetyViolations);
            string verdict = accuracy >= 85f ? "Even pieces" : avg > target * 1.25f ? "Pieces too thick" : avg < target * 0.75f ? "Pieces too thin" : "Uneven pieces";
            detail = $"{verdict}: {Cuts} cuts, avg {avg * 1000f:0.0} mm (target {target * 1000f:0.#} mm, range {tMin * 1000f:0.0}-{tMax * 1000f:0.0})";
            if (SafetyViolations > 0) detail += $", {SafetyViolations} unsafe";
        }

        // Keep the cut pieces (they move to the result item). Returns the pieces' root.
        public GameObject Detach()
        {
            if (container == null) return null;
            foreach (var tp in topples) FinishTopple(tp);
            topples.Clear();
            var c = container;
            c.transform.SetParent(null, true);
            container = null;
            pieces.Clear();
            return c;
        }

        // Cancelled: throw the cuts away and show the whole food again
        public void Restore()
        {
            topples.Clear();
            if (container != null) Object.Destroy(container);
            container = null;
            foreach (var h in hidden) if (h != null) h.enabled = true;
            hidden.Clear(); pieces.Clear();
        }
    }
}
