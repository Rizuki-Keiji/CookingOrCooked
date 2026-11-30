using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CookingMR
{
    // Root of the kitchen counter (built with Tools > Cooking MR > 2. Build Kitchen Scene).
    // Hidden until a mission starts, then placed in front of the player. Its local origin is the counter-top surface.
    [DefaultExecutionOrder(-60)]
    public class KitchenAnchor : MonoBehaviour
    {
        public static KitchenAnchor Instance { get; private set; }

        [Tooltip("Child holding all kitchen visuals")]
        public GameObject station;
        public bool hideUntilMissionStart = true;
        public bool placeInFrontOnFirstMission = true;
        public bool placeInFrontEveryMission = false;
        [Tooltip("Horizontal distance from your eyes to the FRONT edge of the counter")]
        public float frontEdgeDistance = 0.3f;
        public float counterDepth = 0.64f;
        [Tooltip("Counter top height below your eyes")]
        public float counterBelowEyes = 0.55f;
        [Tooltip("Spawned items fall with gravity onto the counter (instead of floating)")]
        public bool itemsUseGravity = true;
        public Transform[] spawnPoints;
        [Tooltip("Thin solid surfaces (counter top, cooktop, cutting board, prep tables) get colliders at least this thick, extending downward, so items can't slip through")]
        public float minSurfaceThickness = 0.06f;
        [Tooltip("Items that fall this far below the counter top are put back on it")]
        public float fallResetDepth = 1.2f;
        public Key recenterKey = Key.R;
        [Header("Sink (wastafel)")]
        [Tooltip("Build a sink with a tap on the counter when the kitchen first appears (skipped if the scene already has a KitchenSink)")]
        public bool addSink = true;
        [Tooltip("Where the sink stands, relative to the counter-top origin (meters). X = right, Z = away from you")]
        public Vector3 sinkLocalPosition = new Vector3(0.5f, 0f, 0.06f);
        public bool createRecenterButton = true;
        [Header("Stove layout")]
        [Tooltip("Total burners on the cooktop (extra ones are copies of the scene's burner, laid out in a 2-column grid)")]
        [Range(1, 6)] public int burnerCount = 4;
        public Vector2 burnerSpacing = new Vector2(0.245f, 0.235f);
        [Tooltip("Put the sink directly to the LEFT of the stove instead of at Sink Local Position")]
        public bool sinkLeftOfStove = true;
        public float sinkGap = 0.035f;
        [Tooltip("Re-arrange the counter at start: cutting board + spawn area on the left, sink in the middle, stove on the right")]
        public bool autoArrangeCounter = true;

        public bool IsShown => station == null ? gameObject.activeInHierarchy : station.activeInHierarchy;
        public float CounterTopY => transform.position.y;

        bool placedOnce;
        int nextSlot;

        void Awake()
        {
            Instance = this;
            if (station == null && transform.childCount > 0) station = transform.GetChild(0).gameObject;
            if (hideUntilMissionStart && station != null) station.SetActive(false);
            ThickenSurfaceColliders();
            LayoutStove();
        }

        // Burner -> where its controls go (kitchen-anchor local) and a short position tag ("Front L")
        readonly Dictionary<Transform, (Vector3 local, string tag)> burnerSlots = new Dictionary<Transform, (Vector3, string)>();
        public bool TryGetBurnerControls(Transform burner, out Vector3 anchorLocal, out string posTag)
        {
            anchorLocal = Vector3.zero; posTag = "";
            if (burner == null || !burnerSlots.TryGetValue(burner, out var s)) return false;
            anchorLocal = s.local; posTag = s.tag; return true;
        }

        static Transform FindDeep(Transform root, string exact)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == exact) return t;
            return null;
        }

        // Sets a child's WORLD size along anchor-local X/Z (keeps Y), assuming it is axis-aligned with the anchor
        static void SetWorldXZ(Transform t, float sizeX, float sizeZ)
        {
            var ls = t.localScale; var ws = t.lossyScale;
            float fx = Mathf.Abs(ws.x) > 1e-6f ? Mathf.Abs(ls.x / ws.x) : 1f;
            float fz = Mathf.Abs(ws.z) > 1e-6f ? Mathf.Abs(ls.z / ws.z) : 1f;
            t.localScale = new Vector3(sizeX * fx * Mathf.Sign(ls.x == 0 ? 1 : ls.x), ls.y, sizeZ * fz * Mathf.Sign(ls.z == 0 ? 1 : ls.z));
        }

        void PlaceLocal(Transform t, float x, float z) { var p = transform.InverseTransformPoint(t.position); t.position = transform.TransformPoint(new Vector3(x, p.y, z)); }

        // Runs while the station is still hidden (before the burners' Start builds flames/controls).
        // Counter, left -> right:  [cutting board (back) + spawn area (front)]  [sink]  [cooktop with a 2x2 burner grid]
        // Burner controls sit in one tidy row on the counter strip in front of the cooktop (Back L, Front L, Front R, Back R).
        void LayoutStove()
        {
            var root = station != null ? station.transform : transform;
            var burners = new List<Transform>();
            KitchenFixture src = null;
            foreach (var f in root.GetComponentsInChildren<KitchenFixture>(true)) if (f.itemId == "stove") { if (src == null) src = f; burners.Add(f.transform); }
            if (src == null) return;

            // Counter bounds (anchor local)
            float hw = 0.73f, zFront = -0.32f, zBack = 0.30f, zMid = 0f;
            var counter = FindDeep(root, "CounterTop");
            if (counter != null)
            {
                var cp = transform.InverseTransformPoint(counter.position);
                hw = Mathf.Abs(counter.lossyScale.x) * 0.5f; float hd = Mathf.Abs(counter.lossyScale.z) * 0.5f;
                zFront = cp.z - hd; zBack = cp.z + hd - 0.02f; zMid = cp.z;
            }

            // Cooktop the burner sits on
            Transform cooktop = FindDeep(root, "Cooktop");
            if (cooktop == null)
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.transform != src.transform && r.sharedMaterial != null && r.sharedMaterial.name.Contains("Cooktop")) { cooktop = r.transform; break; }
            if (cooktop != null && src.transform.IsChildOf(cooktop)) cooktop = null;

            while (burners.Count < burnerCount)
            {
                var clone = Instantiate(src.gameObject, src.transform.parent);
                clone.name = src.name + "_" + (burners.Count + 1);
                burners.Add(clone.transform);
            }
            for (int i = burnerCount; i < burners.Count; i++) burners[i].gameObject.SetActive(false);
            if (burners.Count > burnerCount) burners.RemoveRange(burnerCount, burners.Count - burnerCount);

            int cols = burnerCount > 1 ? 2 : 1, rows = Mathf.CeilToInt(burnerCount / (float)cols);
            float rad = Mathf.Abs(src.transform.lossyScale.x) * 0.5f;
            float topW = Mathf.Max(cooktop != null ? Mathf.Abs(cooktop.lossyScale.x) : 0f, (cols - 1) * burnerSpacing.x + rad * 2f + 0.1f);
            float topD = Mathf.Max(cooktop != null ? Mathf.Abs(cooktop.lossyScale.z) : 0f, (rows - 1) * burnerSpacing.y + rad * 2f + 0.08f);
            topD = Mathf.Min(topD, (zBack - zFront) - 0.1f); // leave a strip in front for the controls
            float cx = hw - 0.03f - topW * 0.5f;              // cooktop flush with the right end of the counter
            float cz = zBack - topD * 0.5f;                    // pushed to the back, controls strip in front
            if (cooktop != null) { SetWorldXZ(cooktop, topW, topD); PlaceLocal(cooktop, cx, cz); }
            float cookLeft = cx - topW * 0.5f, cookFront = cz - topD * 0.5f;

            // Burners in a grid, rings centred under each one
            var rings = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name.StartsWith("BurnerRing")) rings.Add(t);
            var slots = new List<(Transform b, int col, int row, float x, float z)>();
            for (int i = 0; i < burners.Count; i++)
            {
                int col = i % cols, row = i / cols;
                float lx = cx + (col - (cols - 1) * 0.5f) * burnerSpacing.x;
                float lz = cz + ((rows - 1) * 0.5f - row) * burnerSpacing.y;   // row 0 = back
                PlaceLocal(burners[i], lx, lz);
                slots.Add((burners[i], col, row, lx, lz));
                if (rings.Count > 0)
                {
                    Transform ring = i < rings.Count ? rings[i] : Instantiate(rings[0].gameObject, rings[0].parent).transform;
                    if (i >= rings.Count) { ring.name = "BurnerRing" + (i + 1); rings.Add(ring); }
                    ring.gameObject.SetActive(true);
                    PlaceLocal(ring, lx, lz);
                    SetWorldXZ(ring, rad * 2f + 0.035f, rad * 2f + 0.035f);
                }
            }
            for (int i = burners.Count; i < rings.Count; i++) rings[i].gameObject.SetActive(false);
            // The old painted knobs on the cabinet front did nothing; the real controls are built per burner
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Knob") && t.GetComponent<KitchenFixture>() == null && t.parent == root) t.gameObject.SetActive(false);

            // Control order left -> right like a real range: col 0 back..front, col 1 front..back, ...
            var ordered = new List<(Transform b, int col, int row, float x, float z)>(slots);
            ordered.Sort((a, b) => a.col != b.col ? a.col.CompareTo(b.col) : (a.col % 2 == 0 ? a.row.CompareTo(b.row) : b.row.CompareTo(a.row)));
            burnerSlots.Clear();
            float strip = topW / Mathf.Max(1, ordered.Count);
            float ctrlZ = (cookFront + zFront) * 0.5f;
            for (int i = 0; i < ordered.Count; i++)
            {
                var s = ordered[i];
                string rowTag = rows == 1 ? "" : rows == 2 ? (s.row == 0 ? "Back" : "Front") : (s.row == 0 ? "Back" : s.row == rows - 1 ? "Front" : "Mid");
                string colTag = cols == 1 ? "" : (s.col == 0 ? "L" : "R");
                string posTag = (rowTag + " " + colTag).Trim();
                if (posTag == "") posTag = "Burner";
                burnerSlots[s.b] = (new Vector3(cookLeft + strip * (i + 0.5f), 0.02f, ctrlZ), posTag);
            }

            // Sink directly to the LEFT of the cooktop
            float halfSink = 0.36f * 0.5f;
            var existingSink = FindFirstObjectByType<KitchenSink>(FindObjectsInactive.Include);
            if (existingSink != null) halfSink = existingSink.basinSize.x * 0.5f;
            float sinkX = cookLeft - sinkGap - halfSink;
            if (sinkLeftOfStove)
            {
                sinkLocalPosition = new Vector3(sinkX, sinkLocalPosition.y, zMid - 0.03f);
                if (existingSink != null && existingSink.transform.IsChildOf(transform)) existingSink.transform.position = transform.TransformPoint(sinkLocalPosition);
            }
            if (!autoArrangeCounter) return;

            // Left zone: cutting board at the back, spawn area at the front
            float zoneL = -hw + 0.03f, zoneR = (sinkLeftOfStove ? sinkX - halfSink : cookLeft) - 0.035f;
            float zoneW = Mathf.Max(0.2f, zoneR - zoneL), zoneX = (zoneL + zoneR) * 0.5f;
            float splitZ = zMid + 0.02f;
            var board = FindDeep(root, "CuttingBoard");
            float boardZ = (splitZ + zBack) * 0.5f;
            if (board != null)
            {
                float bw = Mathf.Min(Mathf.Abs(board.lossyScale.x), zoneW - 0.04f), bd = Mathf.Min(Mathf.Abs(board.lossyScale.z), zBack - splitZ - 0.02f);
                SetWorldXZ(board, bw, bd); PlaceLocal(board, zoneX, boardZ);
            }
            float spawnD = splitZ - zFront - 0.05f, spawnZ = zFront + 0.025f + spawnD * 0.5f;
            var area = FindDeep(root, "SpawnArea");
            if (area != null) { SetWorldXZ(area, zoneW - 0.02f, spawnD); PlaceLocal(area, zoneX, spawnZ); }
            var label = FindDeep(root, "SpawnLabel");
            if (label != null) PlaceLocal(label, zoneX, spawnZ - spawnD * 0.5f + 0.025f);

            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                float dx = Mathf.Min(0.12f, (zoneW - 0.1f) / 2f), dz = Mathf.Min(0.065f, spawnD * 0.3f);
                var pts = new List<Vector2>
                {
                    new Vector2(zoneX - dx, spawnZ - dz * 0.4f), new Vector2(zoneX, spawnZ - dz * 0.4f), new Vector2(zoneX + dx, spawnZ - dz * 0.4f),
                    new Vector2(zoneX - dx * 0.5f, spawnZ + dz), new Vector2(zoneX + dx * 0.5f, spawnZ + dz),
                    new Vector2(zoneX, boardZ),
                };
                for (int i = 0; i < spawnPoints.Length; i++)
                {
                    if (spawnPoints[i] == null) continue;
                    var p = pts[i % pts.Count];
                    var lp = transform.InverseTransformPoint(spawnPoints[i].position);
                    float y = Mathf.Max(lp.y, 0.07f) + (i / pts.Count) * 0.08f;
                    spawnPoints[i].position = transform.TransformPoint(new Vector3(p.x, y, p.y));
                }
            }
        }

        void ThickenSurfaceColliders()
        {
            var root = station != null ? station.transform : transform;
            foreach (var bc in root.GetComponentsInChildren<BoxCollider>(true))
            {
                if (bc.isTrigger) continue;
                var t = bc.transform;
                if (Vector3.Dot(t.up, Vector3.up) < 0.95f) continue; // only flat, horizontal surfaces
                float sy = Mathf.Abs(t.lossyScale.y);
                if (sy < 1e-6f) continue;
                if (bc.size.y * sy >= minSurfaceThickness) continue;
                float top = bc.center.y + bc.size.y * 0.5f; // keep the top exactly where it is
                float h = minSurfaceThickness / sy;
                bc.size = new Vector3(bc.size.x, h, bc.size.z);
                bc.center = new Vector3(bc.center.x, top - h * 0.5f, bc.center.z);
            }
        }

        void Start()
        {
            if (createRecenterButton)
            {
                var parent = station != null ? station.transform : transform;
                // On the backsplash at the far left, so it doesn't sit on the spawn area
                float hw = 0.73f, zb = 0.3f;
                var counter = FindDeep(parent, "CounterTop");
                if (counter != null) { hw = Mathf.Abs(counter.lossyScale.x) * 0.5f; zb = transform.InverseTransformPoint(counter.position).z + Mathf.Abs(counter.lossyScale.z) * 0.5f - 0.012f; }
                Vector3 w = transform.TransformPoint(new Vector3(-hw + 0.09f, 0.11f, zb));
                var b = RuntimeUI.Button(parent, "Recenter", parent.InverseTransformPoint(w), new Vector2(0.1f, 0.035f), RuntimeUI.NeutralColor, PlaceInFront, 10);
                b.transform.rotation = transform.rotation; // upright on the wall, facing you
            }
        }

        public void OnMissionStart()
        {
            if (station != null) station.SetActive(true);
            if (addSink) KitchenSink.EnsureInKitchen(this);
            if (placeInFrontEveryMission || (placeInFrontOnFirstMission && !placedOnce)) PlaceInFront();
            nextSlot = 0;
        }

        void Update()
        {
            var kb = DebugShortcuts.Keyboard;
            if (kb != null && kb[recenterKey].wasPressedThisFrame && IsShown) PlaceInFront();
        }

        public void PlaceInFront()
        {
            var head = RuntimeUI.Head();
            if (head == null) return;
            Vector3 fwd = head.forward; fwd.y = 0;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 pos = head.position + fwd * (frontEdgeDistance + counterDepth * 0.5f);
            pos.y = head.position.y - counterBelowEyes;
            MoveTo(pos, Quaternion.LookRotation(fwd, Vector3.up));
            placedOnce = true;
        }

        // Moves the counter and keeps live items in the same place relative to it.
        public void MoveTo(Vector3 pos, Quaternion rot)
        {
            var moved = new List<(Transform t, Vector3 lp, Quaternion lr)>();
            if (CookingManager.Instance != null)
                foreach (var it in CookingManager.Instance.LiveItems)
                    if (it != null)
                        moved.Add((it.transform, transform.InverseTransformPoint(it.transform.position),
                                   Quaternion.Inverse(transform.rotation) * it.transform.rotation));

            transform.SetPositionAndRotation(pos, rot);

            foreach (var m in moved)
            {
                Vector3 p = transform.TransformPoint(m.lp);
                Quaternion r = transform.rotation * m.lr;
                var rb = m.t.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                    rb.position = p; rb.rotation = r;
                }
                m.t.SetPositionAndRotation(p, r);
            }
            Physics.SyncTransforms();
        }

        public Vector3 FindFreeSpawnPoint()
        {
            int n = spawnPoints != null ? spawnPoints.Length : 0;
            if (n == 0)
            {
                int slot = nextSlot++ % 5;
                return transform.TransformPoint(new Vector3((slot - 2) * 0.13f, 0.06f, -0.08f));
            }
            for (int tries = 0; tries < n; tries++)
            {
                var sp = spawnPoints[nextSlot % n]; nextSlot++;
                if (sp == null) continue;
                Vector3 p = sp.position;
                bool free = true;
                if (CookingManager.Instance != null)
                    foreach (var it in CookingManager.Instance.LiveItems)
                    {
                        if (it == null) continue;
                        Vector3 a = it.transform.position - p; a.y = 0;
                        if (a.magnitude < 0.1f) { free = false; break; }
                    }
                if (free) return p;
            }
            var f = spawnPoints[nextSlot++ % n];
            return f != null ? f.position + Vector3.up * 0.1f : transform.position + Vector3.up * 0.1f;
        }
    }
}
