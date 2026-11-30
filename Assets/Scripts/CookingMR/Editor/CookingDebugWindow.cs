using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CookingMR.EditorTools
{
    // Tools > Cooking MR > Debug Panel
    // Buttons for everything the keyboard shortcuts did, so nothing clashes with the Meta XR Simulator's keys.
    // It is a normal editor tab: dock it next to the Game view and click it while in Play mode.
    public class CookingDebugWindow : EditorWindow
    {
        const string MouseButtonPref = "CookingMR.Debug.MouseButton";
        Vector2 scroll;
        bool holdMenuStill;
        double nextRepaint;

        [MenuItem("Tools/Cooking MR/Debug Panel")]
        static void Open() => GetWindow<CookingDebugWindow>("Cooking Debug");

        void OnEnable() => EditorApplication.update += Tick;
        void OnDisable() { EditorApplication.update -= Tick; DebugShortcuts.SetSimulateGesture(false); }

        void Tick()
        {
            if (!Application.isPlaying) { holdMenuStill = false; return; }
            if (holdMenuStill) MenuInteraction.HandNear(); // same signal a fingertip near the panel gives
            ApplyMouseButton();
            if (EditorApplication.timeSinceStartup > nextRepaint) { nextRepaint = EditorApplication.timeSinceStartup + 0.25; Repaint(); }
        }

        static void ApplyMouseButton()
        {
            var m = Object.FindFirstObjectByType<DebugMouseUI>(FindObjectsInactive.Include);
            if (m != null) m.clickButton = (DebugMouseUI.MouseButtonChoice)EditorPrefs.GetInt(MouseButtonPref, 0);
        }

        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);

            // ---------- Input settings ----------
            EditorGUILayout.LabelField("Debug input", EditorStyles.boldLabel);
            DebugShortcuts.KeyboardEnabled = EditorGUILayout.ToggleLeft(
                new GUIContent("Keyboard shortcuts (B, T, M, 1-9, R, G, Z/X)", "Turn off when the Meta XR Simulator uses these keys"),
                DebugShortcuts.KeyboardEnabled);
            DebugShortcuts.MouseUIEnabled = EditorGUILayout.ToggleLeft(
                new GUIContent("Mouse clicks on the menus (Game view)", "Hover, click, drag and wheel-scroll the world-space menus"),
                DebugShortcuts.MouseUIEnabled);
            using (new EditorGUI.DisabledScope(!DebugShortcuts.MouseUIEnabled))
            {
                var current = (DebugMouseUI.MouseButtonChoice)EditorPrefs.GetInt(MouseButtonPref, 0);
                var picked = (DebugMouseUI.MouseButtonChoice)EditorGUILayout.EnumPopup(
                    new GUIContent("Click with", "Use Middle if the simulator already uses the left button"), current);
                if (picked != current) EditorPrefs.SetInt(MouseButtonPref, (int)picked);
            }

            if (!Application.isPlaying)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox("Enter Play mode to use the buttons below.", MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }

            var sensor = Object.FindFirstObjectByType<MenuSensor>(FindObjectsInactive.Include);
            var mm = MissionManager.Instance;
            var spawn = mm != null ? mm.GetComponent<SpawnMenu>() : null;

            // ---------- Main menu ----------
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Main menu", EditorStyles.boldLabel);
            if (sensor == null) EditorGUILayout.HelpBox("No MenuSensor in the scene.", MessageType.Warning);
            else
            {
                if (GUILayout.Button(sensor.IsMenuOpen ? "Close main menu" : "Open main menu (in front of camera)", GUILayout.Height(26)))
                    sensor.DebugToggleMenu();
                holdMenuStill = EditorGUILayout.ToggleLeft(
                    new GUIContent("Pretend a finger is on the menu (it must not move)", "Tests the 'menu jumps away' fix: walk/turn in the simulator while this is ticked"),
                    holdMenuStill);
                EditorGUILayout.LabelField("Menu busy (frozen):", MenuInteraction.IsBusy() ? "yes" : "no");
            }

            // ---------- Missions ----------
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Missions", EditorStyles.boldLabel);
            if (mm == null) EditorGUILayout.HelpBox("No MissionManager in the scene (run Tools > Cooking MR > 1. Setup Scene).", MessageType.Warning);
            else
            {
                EditorGUILayout.LabelField("Status:", mm.InMission ? $"In mission {mm.CurrentMissionIndex}" : "No mission running");
                for (int i = 0; i < mm.Slots.Count; i++)
                {
                    var m = mm.Slots[i];
                    string label = m == null ? $"{i}: (empty slot)" : $"{i}: {m.missionName}{(m.locked ? "  [locked]" : "")}";
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(label);
                        using (new EditorGUI.DisabledScope(m == null))
                            if (GUILayout.Button("Start", GUILayout.Width(60))) mm.StartMission(i);
                    }
                }
                using (new EditorGUI.DisabledScope(!mm.InMission))
                {
                    if (mm.InMission) EditorGUILayout.LabelField("Mistakes:", $"{mm.Mistakes} (-{mm.TimePenalty:0}s)");
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Add a test mistake")) mm.ReportMistake("Test mistake (debug)");
                        if (GUILayout.Button("Give up current mission")) mm.GiveUp();
                    }
                }
            }

            // ---------- Spawn menu ----------
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Spawn menu", EditorStyles.boldLabel);
            if (spawn == null) EditorGUILayout.HelpBox("Spawn menu not found.", MessageType.Warning);
            else if (mm == null || !mm.InMission) EditorGUILayout.HelpBox("Start a mission first.", MessageType.Info);
            else
            {
                if (GUILayout.Button(spawn.IsOpen ? "Close spawn menu" : "Open spawn menu (in front of camera)", GUILayout.Height(26)))
                {
                    if (spawn.IsOpen) spawn.Close(); else spawn.OpenInFront();
                }
                using (new EditorGUI.DisabledScope(!spawn.IsOpen))
                {
                    if (!spawn.IsOpen) EditorGUILayout.LabelField("Open the spawn menu to spawn items.", EditorStyles.miniLabel);
                    var items = spawn.Items;
                    for (int i = 0; i < items.Count; i += 3)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                            for (int j = i; j < Mathf.Min(i + 3, items.Count); j++)
                                if (items[j] != null && GUILayout.Button(items[j].displayName)) spawn.RequestSpawn(items[j]);
                    }
                }

                EditorGUILayout.Space();
                bool held = GUILayout.Toggle(DebugShortcuts.SimulateGestureHeld,
                    new GUIContent("Simulate cooking gesture (stir / flick / hold / tilt)", "Same as holding the gesture key. Untick and tick again for each flick."),
                    "Button");
                if (held != DebugShortcuts.SimulateGestureHeld) DebugShortcuts.SetSimulateGesture(held);

                var kitchen = KitchenAnchor.Instance;
                using (new EditorGUI.DisabledScope(kitchen == null || !kitchen.IsShown))
                    if (GUILayout.Button("Move kitchen in front of me")) kitchen.PlaceInFront();
            }

            // ---------- Stove & pan heat ----------
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Stove", EditorStyles.boldLabel);
            if (!Application.isPlaying) EditorGUILayout.HelpBox("Enter Play mode and start a mission.", MessageType.None);
            else if (StoveBurner.All.Count == 0) EditorGUILayout.HelpBox("No stove burner found (it appears when a mission starts).", MessageType.None);
            else
            {
                foreach (var b in StoveBurner.All)
                {
                    if (b == null) continue;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string state = b.IsIgniting ? "igniting..." : b.IsLit ? $"ON {b.level} ({b.Output * 100f:0}%)" : "OFF";
                        EditorGUILayout.LabelField(b.name, state, GUILayout.MinWidth(160));
                        if (GUILayout.Button(b.IsLit || b.IsIgniting ? "Turn off" : "Ignite (knob)", GUILayout.Width(100))) b.PressKnob();
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Low")) b.SetLevel(StoveBurner.Level.Low);
                        if (GUILayout.Button("Medium")) b.SetLevel(StoveBurner.Level.Medium);
                        if (GUILayout.Button("High")) b.SetLevel(StoveBurner.Level.High);
                    }
                }
                foreach (var pan in Object.FindObjectsByType<PanHeat>(FindObjectsSortMode.None))
                    EditorGUILayout.LabelField(pan.name, $"food {pan.FoodTemp:0}°C   hottest zone {pan.MaxZoneTemp:0}°C   speed x{pan.FoodCookRate:0.0}");
                if (GUILayout.Button("Put a pan on the burner"))
                {
                    var burner = StoveBurner.All[0];
                    var pan = Object.FindFirstObjectByType<PanHeat>();
                    if (pan == null) Debug.Log("[CookingMR] No pan in the scene. Spawn one first.");
                    else
                    {
                        Vector3 p = burner.Center + Vector3.up * 0.01f;
                        var rb = pan.GetComponent<Rigidbody>();
                        if (rb != null) { if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; rb.position = p; rb.rotation = Quaternion.identity; }
                        pan.transform.SetPositionAndRotation(p, Quaternion.identity);
                    }
                }
                Repaint();
            }

            // ---------- Scene ----------
            EditorGUILayout.Space();
            if (GUILayout.Button("Reload scene")) SceneManager.LoadScene(SceneManager.GetActiveScene().name);

            EditorGUILayout.EndScrollView();
        }
    }
}
