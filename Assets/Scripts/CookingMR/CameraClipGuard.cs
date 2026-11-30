using System.Collections.Generic;
using UnityEngine;

namespace CookingMR
{
    // Stops the "inside an object" view (a big grey/black gradient filling the headset) when your head moves into
    // something: the counter, a pot, a pan, a wall of the kitchen...
    // In VR the camera can't be pushed back (that would make you sick), so anything that comes closer to the eyes than
    // 'clearance' fades out smoothly (and comes back when you lean out), like most VR games do.
    //  - Physical objects: colliders around the head (exact distance with ClosestPoint)
    //  - Visual-only meshes (liquid volumes, decor without colliders): renderer bounds that contain the head
    // Your own hands, the lens-wetness drops and UI attached to the camera rig are never hidden. Created automatically.
    public class CameraClipGuard : MonoBehaviour
    {
        public static CameraClipGuard Instance { get; private set; }
        [Tooltip("Anything closer to the eyes than this (m) is hidden")]
        public float clearance = 0.09f;
        [Tooltip("Show a soft dark edge while you're inside something (tells you to lean out)")]
        public bool edgeHint = true;

        readonly HashSet<Renderer> hiddenNow = new HashSet<Renderer>();
        readonly HashSet<Renderer> wanted = new HashSet<Renderer>();
        readonly List<Renderer> tmp = new List<Renderer>();
        readonly Collider[] hits = new Collider[48];
        float scanTimer, insideAmount;
        Renderer[] sceneRenderers = new Renderer[0];
        float rendererRefresh;
        GameObject hint; Material hintMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance == null && Object.FindFirstObjectByType<CameraClipGuard>() == null)
                new GameObject("CameraClipGuard (auto)").AddComponent<CameraClipGuard>();
        }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; RestoreAll(); }
        void OnDisable() { RestoreAll(); }

        void RestoreAll()
        {
            foreach (var r in hiddenNow) if (r != null) r.forceRenderingOff = false;
            hiddenNow.Clear();
        }

        static bool IsOwnRig(Transform t, Transform cam)
        {
            // hands, controllers, UI and lens effects live under the XR rig / camera
            if (t.IsChildOf(cam)) return true;
            if (t.GetComponentInParent<Canvas>() != null) return true;
            for (var p = t; p != null; p = p.parent)
            {
                string n = p.name;
                if (n.IndexOf("Hand", System.StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Controller", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (p.GetComponent<CookingItem>() != null) return false;
            }
            return false;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            float clear = Mathf.Max(clearance, cam.nearClipPlane * 2.5f);
            wanted.Clear();

            // Physical objects
            int n = Physics.OverlapSphereNonAlloc(eye, clear, hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i];
                if (c == null || IsOwnRig(c.transform, cam.transform)) continue;
                Vector3 cp = c is MeshCollider mc && !mc.convex ? c.bounds.ClosestPoint(eye) : c.ClosestPoint(eye);
                if ((cp - eye).sqrMagnitude > clear * clear) continue;
                Transform root = RootOf(c.transform);
                root.GetComponentsInChildren(false, tmp);
                foreach (var r in tmp) if (r != null && !(r is ParticleSystemRenderer) && !r.transform.IsChildOf(cam.transform)) wanted.Add(r);
            }

            // Visual-only meshes whose box contains the eye (refreshed list, not every frame)
            rendererRefresh -= Time.deltaTime;
            if (rendererRefresh <= 0f) { rendererRefresh = 1f; sceneRenderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None); }
            foreach (var r in sceneRenderers)
            {
                if (r == null || wanted.Contains(r) || r.transform.IsChildOf(cam.transform)) continue;
                if (!r.enabled && !hiddenNow.Contains(r)) continue;
                var b = r.bounds;
                if (b.size.sqrMagnitude < 1e-6f) continue;
                b.Expand(clear * 0.5f);
                if (!b.Contains(eye)) continue;
                if (IsOwnRig(r.transform, cam.transform)) continue;
                // big boxes (a whole counter, room mesh) only count if the eye is really near a surface
                var col = r.GetComponent<Collider>();
                if (col == null && b.size.magnitude > 1.2f) continue;
                wanted.Add(r);
            }

            foreach (var r in wanted) if (r != null && !hiddenNow.Contains(r)) { r.forceRenderingOff = true; hiddenNow.Add(r); }
            tmp.Clear();
            foreach (var r in hiddenNow) if (r == null || !wanted.Contains(r)) tmp.Add(r);
            foreach (var r in tmp) { if (r != null) r.forceRenderingOff = false; hiddenNow.Remove(r); }

            insideAmount = Mathf.MoveTowards(insideAmount, wanted.Count > 0 ? 1f : 0f, Time.deltaTime * 4f);
            UpdateHint(cam);
        }

        static Transform RootOf(Transform t)
        {
            var item = t.GetComponentInParent<CookingItem>(); if (item != null) return item.transform;
            var rb = t.GetComponentInParent<Rigidbody>(); if (rb != null) return rb.transform;
            if (t.name == "Solids" || (t.parent != null && t.parent.name == "Solids")) return t.parent != null && t.parent.name == "Solids" ? t.parent.parent : t.parent;
            return t;
        }

        // Soft vignette while the head is inside something (not a grey wall: you still see the scene)
        void UpdateHint(Camera cam)
        {
            if (!edgeHint) { if (hint != null) hint.SetActive(false); return; }
            if (hint == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) return;
                hint = GameObject.CreatePrimitive(PrimitiveType.Quad);
                hint.name = "ClipEdgeHint";
                Destroy(hint.GetComponent<Collider>());
                hintMat = new Material(sh);
                hintMat.SetFloat("_Surface", 1f); hintMat.SetFloat("_Blend", 0f);
                hintMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                hintMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                hintMat.SetInt("_ZWrite", 0); hintMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                hintMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                hintMat.renderQueue = 4000;
                var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
                {
                    float d = new Vector2(x / 31.5f - 1f, y / 31.5f - 1f).magnitude;
                    tex.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(0f, 0.55f, (d - 0.55f) / 0.5f)));
                }
                tex.Apply();
                hintMat.SetTexture("_BaseMap", tex);
                var mr = hint.GetComponent<MeshRenderer>(); mr.sharedMaterial = hintMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                hint.transform.SetParent(cam.transform, false);
            }
            bool on = insideAmount > 0.01f;
            hint.SetActive(on);
            if (!on) return;
            float dist = Mathf.Max(cam.nearClipPlane * 1.2f, 0.015f);
            float h = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.15f;
            hint.transform.localPosition = new Vector3(0, 0, dist);
            hint.transform.localRotation = Quaternion.identity;
            hint.transform.localScale = new Vector3(h * Mathf.Max(1f, cam.aspect), h, 1f);
            hintMat.SetColor("_BaseColor", new Color(1, 1, 1, insideAmount));
        }
    }
}
