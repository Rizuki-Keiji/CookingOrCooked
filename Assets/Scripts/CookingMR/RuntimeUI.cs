using System;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Tiny helper to build world-space panels/buttons from code (no Canvas setup needed).
    // Convention: a panel root's +Z points AWAY from the viewer (quads/TMP are readable from -Z).
    public static class RuntimeUI
    {
        public static readonly Color PanelColor = new Color(0.08f, 0.09f, 0.11f, 0.85f);
        public static readonly Color ButtonColor = new Color(0.22f, 0.45f, 0.75f, 0.95f);
        public static readonly Color DangerColor = new Color(0.75f, 0.25f, 0.25f, 0.95f);
        public static readonly Color NeutralColor = new Color(0.35f, 0.35f, 0.38f, 0.95f);
        public static readonly Color GoodColor = new Color(0.25f, 0.65f, 0.35f, 0.95f);

        static Shader s_Shader;

        public static Material MakeMaterial(Color c)
        {
            if (s_Shader == null) s_Shader = Shader.Find("Sprites/Default"); // always included in builds, supports alpha, no culling
            var m = new Material(s_Shader) { color = c };
            return m;
        }

        // Transparent queue + sorting order (kept below the overlay range)
        public static int QueueFor(int order) => 3000 + Mathf.Clamp(order, 0, 990);

        static Mesh s_QuadMesh;

        // Same geometry as Unity's built-in Quad: 1x1, centered, in local XY, front face toward -Z.
        static Mesh QuadMesh()
        {
            if (s_QuadMesh != null) return s_QuadMesh;
            var m = new Mesh { name = "RuntimeUI_Quad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 3, 1, 3, 0, 2 };
            m.RecalculateBounds();
            s_QuadMesh = m;
            return m;
        }

        public static GameObject Quad(Transform parent, string name, Vector3 localPos, Vector2 size, Color c, int order)
        {
            // Built from a MeshFilter + MeshRenderer instead of CreatePrimitive, so there is no collider to remove.
            // (DestroyImmediate is forbidden when this runs from physics trigger/contact callbacks, e.g. GestureTask.BuildUI.)
            var go = new GameObject(name);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            go.AddComponent<MeshRenderer>();
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = MakeMaterial(c);
            r.sharedMaterial.renderQueue = QueueFor(order); // explicit draw order: panel first, then text on top
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        // fontSize ~ height in millimeters
        public static TextMeshPro Text(Transform parent, string name, Vector3 localPos, Vector2 sizeMeters, float fontSize,
            TextAlignmentOptions align, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshPro>();
            if (t.font == null && TMP_Settings.defaultFontAsset != null) t.font = TMP_Settings.defaultFontAsset;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one * 0.01f;
            t.rectTransform.sizeDelta = sizeMeters * 100f;
            t.fontSize = fontSize;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            t.color = Color.white;
            t.richText = true;
            var r = go.GetComponent<Renderer>();
            if (r != null) r.sortingOrder = order;
            // Own material instance with a queue above its panel, so the text can never be hidden behind the background quad
            if (t.font != null && t.fontSharedMaterial != null) t.fontMaterial.renderQueue = QueueFor(order);
            return t;
        }

        public static TouchButton3D Button(Transform parent, string label, Vector3 localPos, Vector2 size, Color c, Action onPress,
            float fontSize = 14f, int order = 10)
        {
            var root = new GameObject("Btn_" + label);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.identity;

            var bg = Quad(root.transform, "BG", Vector3.zero, size, c, order);
            var txt = Text(root.transform, "Label", new Vector3(0, 0, -0.002f), size, fontSize, TextAlignmentOptions.Center, order + 1);
            txt.text = label;

            // Touch volume sticks out 3 cm toward the viewer so a fingertip "press" registers before passing through.
            var col = root.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(size.x, size.y, 0.035f);
            col.center = new Vector3(0, 0, -0.012f);

            var b = root.AddComponent<TouchButton3D>();
            b.Init(bg.GetComponent<Renderer>(), c, onPress, txt);
            return b;
        }

        // Rotation that makes a panel at 'pos' face the viewer at 'head' (yaw only = no tilt)
        public static Quaternion FaceViewerFlat(Vector3 pos, Vector3 head)
        {
            Vector3 dir = pos - head; dir.y = 0;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            return Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        public static Transform Head()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform : null;
        }

        // NOTE: never use '??' with Unity objects (destroyed/missing objects are "fake null")
        public static T GetOrAdd<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            if (c == null) c = go.AddComponent<T>();
            return c;
        }

        public static string FormatTime(float seconds)
        {
            if (seconds < 0) seconds = 0;
            int s = Mathf.CeilToInt(seconds);
            return $"{s / 60:00}:{s % 60:00}";
        }
    }
}
