using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace CookingMR.EditorSetup
{
    /// <summary>
    /// Tools > Cooking MR > 6. Check & Fix Mixed Reality (Passthrough)
    /// Checks every setting the real-world background depends on and fixes what it can.
    /// Uses serialized field names only, so it does not depend on Meta / OpenXR editor APIs.
    /// </summary>
    public static class MixedRealitySetupCheck
    {
        const string OculusConfigPath = "Assets/Oculus/OculusProjectConfig.asset";
        const string OpenXRSettingsPath = "Assets/XR/Settings/OpenXR Package Settings.asset";
        const string ManifestPath = "Assets/Plugins/Android/AndroidManifest.xml";

        static StringBuilder _log;
        static int _fixed, _problems;

        [MenuItem("Tools/Cooking MR/6. Check & Fix Mixed Reality (Passthrough)")]
        public static void Run()
        {
            _log = new StringBuilder();
            _fixed = 0; _problems = 0;

            CheckProjectConfig();
            CheckOpenXR();
            CheckManifest();
            CheckRenderPipelines();
            CheckScene();

            string summary = (_problems == 0 ? "Mixed Reality setup looks correct." : _problems + " problem(s) need your attention (see Console).")
                             + (_fixed > 0 ? "\n" + _fixed + " setting(s) were fixed automatically. Save the scene and project." : "");
            Debug.Log("[MR Check]\n" + _log + "\n" + summary);
            EditorUtility.DisplayDialog("Mixed Reality check", summary + "\n\nFull report is in the Console.", "OK");
        }

        static void Ok(string m) { _log.AppendLine("  OK    " + m); }
        static void Fixed(string m) { _fixed++; _log.AppendLine("  FIXED " + m); }
        static void Problem(string m) { _problems++; _log.AppendLine("  !!    " + m); }
        static void Note(string m) { _log.AppendLine("  note  " + m); }

        // ---------------------------------------------------------------- Meta project config
        static void CheckProjectConfig()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<ScriptableObject>(OculusConfigPath);
            if (cfg == null) { Problem("Meta project config not found at " + OculusConfigPath + ". Open Meta > Tools > Project Setup Tool."); return; }
            var so = new SerializedObject(cfg);
            var p = so.FindProperty("_insightPassthroughSupport");
            if (p == null) { Note("Could not read 'Passthrough Support' (SDK changed field name). Check it manually in the OVRManager inspector."); return; }
            if (p.intValue != 2) { p.intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(cfg); Fixed("Passthrough Support set to Required."); }
            else Ok("Passthrough Support = Required.");
        }

        // ---------------------------------------------------------------- OpenXR features
        static void CheckOpenXR()
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(OpenXRSettingsPath);
            if (all == null || all.Length == 0) { Note("OpenXR settings asset not found; skipping OpenXR checks."); return; }

            bool foundMeta = false;
            foreach (var o in all)
            {
                if (o == null) continue;
                string type = o.GetType().Name;
                bool android = o.name.EndsWith("Android");
                if (!android) continue;

                if (type == "MetaXRFeature")
                {
                    foundMeta = true;
                    var so = new SerializedObject(o);
                    var en = so.FindProperty("m_enabled");
                    if (en != null && !en.boolValue) { en.boolValue = true; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(o); Fixed("OpenXR 'Meta XR Feature' enabled for Android."); }
                    else Ok("OpenXR 'Meta XR Feature' enabled for Android (needed for passthrough).");
                }
                else if (type == "ARCameraFeature")
                {
                    var so = new SerializedObject(o);
                    var en = so.FindProperty("m_enabled");
                    if (en != null && en.boolValue)
                    {
                        if (FindByTypeName("ARCameraManager").Count > 0)
                            Problem("Unity's 'Meta Quest: Camera (Passthrough)' feature AND an ARCameraManager are active alongside Meta's passthrough layer. Only one system can own passthrough; remove the ARCameraManager or disable that OpenXR feature.");
                        else
                            Note("Unity's 'Meta Quest: Camera (Passthrough)' feature is on but unused (no ARCameraManager in the scene). Harmless.");
                    }
                }
            }
            if (!foundMeta) Problem("No 'Meta XR Feature' found in OpenXR Android settings. Run Meta > Tools > Project Setup Tool and apply all fixes.");
        }

        // ---------------------------------------------------------------- Android manifest
        static void CheckManifest()
        {
            if (!File.Exists(ManifestPath)) { Note("No custom AndroidManifest; Meta's build step will generate one."); return; }
            string txt = File.ReadAllText(ManifestPath);
            if (txt.Contains("com.oculus.feature.PASSTHROUGH")) Ok("Android manifest declares passthrough.");
            else Problem("Android manifest is missing com.oculus.feature.PASSTHROUGH. Run Meta > Tools > Create store-compatible AndroidManifest.xml.");
        }

        // ---------------------------------------------------------------- URP (HDR must be off)
        static void CheckRenderPipelines()
        {
            var seen = new HashSet<Object>();
            var list = new List<RenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline != null) list.Add(GraphicsSettings.defaultRenderPipeline);
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                var a = QualitySettings.GetRenderPipelineAssetAt(i);
                if (a != null) list.Add(a);
            }
            foreach (var a in list)
            {
                if (!seen.Add(a)) continue;
                var so = new SerializedObject(a);
                var hdr = so.FindProperty("m_SupportsHDR");
                if (hdr == null) continue;
                if (hdr.boolValue) { hdr.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(a); Fixed("HDR turned off on " + a.name + " (HDR removes the transparency passthrough needs)."); }
                else Ok("HDR off on " + a.name + ".");
            }
        }

        // ---------------------------------------------------------------- Scene objects
        static void CheckScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            bool dirty = false;

            // OVRManager
            var mgrs = FindByTypeName("OVRManager");
            if (mgrs.Count == 0) Problem("No OVRManager in the scene (add the Camera Rig building block).");
            foreach (var m in mgrs)
            {
                var so = new SerializedObject(m);
                var p = so.FindProperty("isInsightPassthroughEnabled");
                if (p != null && !p.boolValue) { p.boolValue = true; so.ApplyModifiedProperties(); dirty = true; Fixed("OVRManager: Enable Passthrough turned on."); }
                else Ok("OVRManager: Enable Passthrough is on.");
            }

            // Passthrough layer
            var layers = FindByTypeName("OVRPassthroughLayer");
            if (layers.Count == 0) Problem("No OVRPassthroughLayer in the scene. Add the 'Passthrough' building block (the game also adds one at runtime as a fallback).");
            bool haveUnderlay = false;
            foreach (var l in layers)
            {
                var so = new SerializedObject(l);
                var type = so.FindProperty("overlayType");
                var hidden = so.FindProperty("hidden");
                var opacity = so.FindProperty("textureOpacity_");
                bool changed = false;
                if (type != null && type.intValue != 1 && !haveUnderlay) { type.intValue = 1; changed = true; }
                if (hidden != null && hidden.boolValue) { hidden.boolValue = false; changed = true; }
                if (opacity != null && opacity.floatValue < 0.99f) { opacity.floatValue = 1f; changed = true; }
                if (type != null && type.intValue == 1) haveUnderlay = true;
                var beh = l as Behaviour;
                if (beh != null && (!beh.enabled || !beh.gameObject.activeInHierarchy)) { beh.enabled = true; beh.gameObject.SetActive(true); changed = true; }
                if (changed) { so.ApplyModifiedProperties(); dirty = true; Fixed("Passthrough layer on '" + l.gameObject.name + "' set to visible Underlay, opacity 1."); }
                else Ok("Passthrough layer on '" + l.gameObject.name + "' is a visible Underlay.");
            }

            // Cameras
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (cam.targetTexture != null || !cam.enabled) continue;
                bool changed = false;
                if (cam.clearFlags != CameraClearFlags.SolidColor) { Undo.RecordObject(cam, "MR fix"); cam.clearFlags = CameraClearFlags.SolidColor; changed = true; }
                if (cam.backgroundColor != new Color(0, 0, 0, 0)) { Undo.RecordObject(cam, "MR fix"); cam.backgroundColor = new Color(0, 0, 0, 0); changed = true; }
                if (cam.allowHDR) { Undo.RecordObject(cam, "MR fix"); cam.allowHDR = false; changed = true; }

                foreach (var c in cam.GetComponents<Component>())
                {
                    if (c == null || c.GetType().Name != "UniversalAdditionalCameraData") continue;
                    var so = new SerializedObject(c);
                    var pp = so.FindProperty("m_RenderPostProcessing");
                    if (pp != null && pp.boolValue) { pp.boolValue = false; so.ApplyModifiedProperties(); changed = true; }
                }
                if (changed) { dirty = true; Fixed("Camera '" + cam.name + "' now clears to transparent black, HDR and post-processing off."); }
                else Ok("Camera '" + cam.name + "' clears to transparent black.");
            }

            // Missing scripts (not passthrough related, but worth knowing)
            int missing = 0;
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                missing += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            if (missing > 0) Note(missing + " missing script reference(s) in the scene (e.g. an old GameManager). Not a passthrough problem.");

            if (dirty) EditorSceneManager.MarkSceneDirty(scene);
        }

        static List<Component> FindByTypeName(string typeName)
        {
            var r = new List<Component>();
            foreach (var c in Resources.FindObjectsOfTypeAll<Component>())
            {
                if (c == null || c.GetType().Name != typeName) continue;
                if (EditorUtility.IsPersistent(c)) continue;                 // skip prefab assets
                if (!c.gameObject.scene.IsValid()) continue;
                r.Add(c);
            }
            return r;
        }
    }
}
