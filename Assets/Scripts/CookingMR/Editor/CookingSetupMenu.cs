using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CookingMR.EditorTools
{
    public static class CookingSetupMenu
    {
        const string Root = "Assets/CookingMR";

        [MenuItem("Tools/Cooking MR/1. Setup Scene (creates CookingGame + grab template, removes test eggs)")]
        static void SetupScene()
        {
            var scene = EditorSceneManager.GetActiveScene();

            // 1) Save the Meta grabbable cube as a reusable template prefab
            GameObject template = null;
            foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb.GetType().Name != "Grabbable" || mb.GetComponent<MeshFilter>() == null) continue;
                template = mb.gameObject;
                if (template.name.Contains("Cube")) break;
            }

            GameObject templatePrefab = null;
            if (template != null)
            {
                Directory.CreateDirectory(Root + "/Prefabs");
                string path = Root + "/Prefabs/GrabbableItemTemplate.prefab";
                bool wasActive = template.activeSelf;
                template.SetActive(true);
                templatePrefab = PrefabUtility.SaveAsPrefabAsset(template, path);
                template.SetActive(wasActive);
                // Remove Building Block markers inside the prefab (they are editor bookkeeping only)
                var contents = PrefabUtility.LoadPrefabContents(path);
                foreach (var c in contents.GetComponentsInChildren<MonoBehaviour>(true))
                    if (c != null && c.GetType().Name == "BuildingBlock") Object.DestroyImmediate(c);
                contents.transform.position = Vector3.zero;
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                PrefabUtility.UnloadPrefabContents(contents);
                templatePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Debug.Log("[CookingMR] Saved grab template: " + path);
            }
            else Debug.LogWarning("[CookingMR] No Meta 'Grabbable' with a MeshFilter found. Add a Hand Grab building block to a cube first, then rerun.");

            // 2) CookingGame object
            var mm = Object.FindFirstObjectByType<MissionManager>(FindObjectsInactive.Include);
            if (mm == null)
            {
                var go = new GameObject("CookingGame");
                Undo.RegisterCreatedObjectUndo(go, "Create CookingGame");
                mm = go.AddComponent<MissionManager>();
                go.AddComponent<HandTouchInput>();
                go.AddComponent<CookingManager>();
                go.AddComponent<SpawnMenu>();
                go.AddComponent<QuestHUD>();
                go.AddComponent<ResultOverlay>();
                go.AddComponent<ActionPopup>();
            }
            mm.menuSensor = Object.FindFirstObjectByType<MenuSensor>(FindObjectsInactive.Include);
            var cm = mm.GetComponent<CookingManager>();
            if (cm != null && templatePrefab != null) cm.grabTemplate = templatePrefab;
            EditorUtility.SetDirty(mm);
            if (cm != null) EditorUtility.SetDirty(cm);

            // 3) Remove test objects
            var toDelete = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
            {
                string n = root.name.ToLowerInvariant();
                if (n.StartsWith("egg") || n == "cube" || (templatePrefab != null && root == template)) toDelete.Add(root);
            }
            foreach (var g in toDelete) Undo.DestroyObjectImmediate(g);
            Debug.Log($"[CookingMR] Removed {toDelete.Count} test objects.");

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeObject = mm.gameObject;
        }

        [MenuItem("Tools/Cooking MR/3. Generate Editable Content Assets (items + recipe books + missions)")]
        static void GenerateContent()
        {
            if (!EditorUtility.DisplayDialog("Generate content",
                "This writes items, recipe books and missions (fried egg tutorial, seasoned omelette, placeholders 2-4) into " + Root +
                " and overwrites files with the same names. Continue?", "Generate", "Cancel")) return;

            Directory.CreateDirectory(Root + "/Items");
            Directory.CreateDirectory(Root + "/Recipes");
            Directory.CreateDirectory(Root + "/Missions");
            var items = DefaultCookingContent.Items();
            DefaultCookingContent.RecipeBooks(out var friedEgg, out var omelette);
            var nasiSambal = DefaultCookingContent.IndonesianBook();
            var sambalUlek = DefaultCookingContent.SambalBook();
            var missions = new List<MissionDefinition> { DefaultCookingContent.Tutorial(friedEgg), DefaultCookingContent.SeasonedOmelette(omelette), DefaultCookingContent.NasiSambal(nasiSambal), DefaultCookingContent.SambalUlek(sambalUlek) };
            for (int i = 4; i < DefaultCookingContent.MenuSlots; i++) missions.Add(DefaultCookingContent.Placeholder(i));

            foreach (var i in items) Create(i, $"{Root}/Items/{i.name}.asset");
            Create(friedEgg, $"{Root}/Recipes/{friedEgg.name}.asset");
            Create(omelette, $"{Root}/Recipes/{omelette.name}.asset");
            Create(nasiSambal, $"{Root}/Recipes/{nasiSambal.name}.asset");
            Create(sambalUlek, $"{Root}/Recipes/{sambalUlek.name}.asset");
            foreach (var m in missions) Create(m, $"{Root}/Missions/{m.name}.asset");
            AssetDatabase.SaveAssets();

            var mm = Object.FindFirstObjectByType<MissionManager>(FindObjectsInactive.Include);
            if (mm != null)
            {
                Undo.RecordObject(mm, "Assign content");
                mm.items = new List<ItemDefinition>(items);
                mm.missions = new List<MissionDefinition>(missions);
                EditorUtility.SetDirty(mm);
                EditorSceneManager.MarkSceneDirty(mm.gameObject.scene);
            }
            Debug.Log("[CookingMR] Content assets created in " + Root + ". Edit them in the Inspector, then save the scene.");
        }

        static void Create(Object asset, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(asset, path);
        }

        [MenuItem("Tools/Cooking MR/4. New Mission From Template")]
        static void NewMission()
        {
            Directory.CreateDirectory(Root + "/Missions");
            var mm = Object.FindFirstObjectByType<MissionManager>(FindObjectsInactive.Include);
            int slot = DefaultCookingContent.MenuSlots;
            if (mm != null)
            {
                var used = new HashSet<int>();
                for (int i = 0; i < mm.missions.Count; i++) if (mm.missions[i] != null) used.Add(mm.missions[i].menuIndex >= 0 ? mm.missions[i].menuIndex : i);
                for (int i = 2; i < DefaultCookingContent.MenuSlots; i++) if (!used.Contains(i)) { slot = i; break; }
            }
            var m = DefaultCookingContent.Placeholder(slot);
            m.locked = false;
            m.missionName = $"Mission {slot}: New Dish";
            m.description = "1) Add a Recipe Book (or recipes)  2) List spawnable item ids  3) Add objectives  4) Tune Difficulty.";
            string path = AssetDatabase.GenerateUniqueAssetPath($"{Root}/Missions/Mission_{slot}_New.asset");
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
            if (mm != null)
            {
                Undo.RecordObject(mm, "Add mission");
                mm.missions.Add(m);
                EditorUtility.SetDirty(mm);
                EditorSceneManager.MarkSceneDirty(mm.gameObject.scene);
            }
            Selection.activeObject = m;
            EditorGUIUtility.PingObject(m);
            Debug.Log($"[CookingMR] Created {path} for menu button Mission_{slot}. Fill it in and save the scene.");
        }

        // ================= Kitchen =================
        [MenuItem("Tools/Cooking MR/2. Build Kitchen Scene (counter, stove, trash bin)")]
        static void BuildKitchen()
        {
            var existing = Object.FindFirstObjectByType<KitchenAnchor>(FindObjectsInactive.Include);
            if (existing != null)
            {
                if (!EditorUtility.DisplayDialog("Cooking MR", "A Kitchen already exists in this scene. Replace it?", "Replace", "Cancel")) return;
                Undo.DestroyObjectImmediate(existing.gameObject);
            }
            Directory.CreateDirectory(Root + "/Materials");

            var wood = Mat("Wood", "#9C7650", 0.25f, 0f);
            var woodDark = Mat("WoodDark", "#6F5034", 0.3f, 0f);
            var marble = Mat("CounterTop", "#E6E3DC", 0.55f, 0f);
            var tile = Mat("Backsplash", "#CFE3E8", 0.7f, 0f);
            var metal = Mat("Metal", "#B8BEC6", 0.75f, 0.85f);
            var glass = Mat("Cooktop", "#1C1C20", 0.9f, 0.1f);
            var burnerRed = Mat("BurnerHot", "#C0392B", 0.4f, 0f, "#5A0E08");
            var burnerRing = Mat("BurnerRing", "#3A3A3F", 0.5f, 0.6f);
            var board = Mat("CuttingBoard", "#D2AC78", 0.2f, 0f);
            var spawnMat = Mat("SpawnArea", "#A8D8F0", 0.3f, 0f, "#163848");
            var bin = Mat("TrashBin", "#59636B", 0.5f, 0.4f);
            var jarA = Mat("JarA", "#E07A5F", 0.6f, 0f);
            var jarB = Mat("JarB", "#81B29A", 0.6f, 0f);
            var jarC = Mat("JarC", "#F2CC8F", 0.6f, 0f);

            var root = new GameObject("Kitchen");
            Undo.RegisterCreatedObjectUndo(root, "Build Kitchen");
            root.transform.position = new Vector3(0f, 0.9f, 0.62f); // re-placed in front of the player when a mission starts
            var anchor = root.AddComponent<KitchenAnchor>();
            var station = new GameObject("Station");
            station.transform.SetParent(root.transform, false);
            anchor.station = station;
            var t = station.transform;

            // Local space: origin = counter-top surface centre, +Z = away from the player, front edge at z = -0.32
            // Counter
            Part(t, "Cabinet", PrimitiveType.Cube, new Vector3(0, -0.46f, 0.02f), new Vector3(1.4f, 0.88f, 0.58f), wood, true);
            Part(t, "CounterTop", PrimitiveType.Cube, new Vector3(0, -0.02f, 0), new Vector3(1.46f, 0.04f, 0.64f), marble, true);
            for (int i = 0; i < 3; i++)
            {
                float x = -0.465f + i * 0.465f;
                Part(t, "Door" + i, PrimitiveType.Cube, new Vector3(x, -0.47f, -0.272f), new Vector3(0.44f, 0.78f, 0.012f), woodDark, false);
                Part(t, "Handle" + i, PrimitiveType.Cube, new Vector3(x, -0.15f, -0.284f), new Vector3(0.14f, 0.014f, 0.014f), metal, false);
            }
            // Back wall + shelf
            Part(t, "Backsplash", PrimitiveType.Cube, new Vector3(0, 0.25f, 0.31f), new Vector3(1.46f, 0.5f, 0.02f), tile, true);
            Part(t, "Shelf", PrimitiveType.Cube, new Vector3(0, 0.4f, 0.255f), new Vector3(1.2f, 0.02f, 0.09f), wood, true);
            Part(t, "Jar1", PrimitiveType.Cylinder, new Vector3(-0.45f, 0.45f, 0.255f), new Vector3(0.06f, 0.04f, 0.06f), jarA, false);
            Part(t, "Jar2", PrimitiveType.Cylinder, new Vector3(-0.36f, 0.44f, 0.255f), new Vector3(0.05f, 0.03f, 0.05f), jarB, false);
            Part(t, "Jar3", PrimitiveType.Cylinder, new Vector3(0.4f, 0.455f, 0.255f), new Vector3(0.07f, 0.045f, 0.07f), jarC, false);
            Part(t, "UtensilRail", PrimitiveType.Cylinder, new Vector3(-0.1f, 0.24f, 0.29f), new Vector3(0.012f, 0.3f, 0.012f), metal, false, new Vector3(0, 0, 90));
            for (int i = 0; i < 4; i++)
                Part(t, "HangingUtensil" + i, PrimitiveType.Cube, new Vector3(-0.34f + i * 0.16f, 0.17f, 0.285f), new Vector3(0.025f, 0.13f, 0.006f), metal, false);

            // Cooktop (right) with the stove burner fixture
            Part(t, "Cooktop", PrimitiveType.Cube, new Vector3(0.45f, 0.006f, 0.0f), new Vector3(0.52f, 0.012f, 0.46f), glass, true);
            Part(t, "BurnerRing1", PrimitiveType.Cylinder, new Vector3(0.36f, 0.0125f, -0.07f), new Vector3(0.24f, 0.001f, 0.24f), burnerRing, false);
            var burner = Part(t, "StoveBurner", PrimitiveType.Cylinder, new Vector3(0.36f, 0.0135f, -0.07f), new Vector3(0.19f, 0.0015f, 0.19f), burnerRed, false);
            burner.AddComponent<KitchenFixture>().itemId = "stove";
            Part(t, "BurnerRing2", PrimitiveType.Cylinder, new Vector3(0.58f, 0.0125f, 0.13f), new Vector3(0.17f, 0.001f, 0.17f), burnerRing, false);
            for (int i = 0; i < 3; i++)
                Part(t, "Knob" + i, PrimitiveType.Cylinder, new Vector3(0.3f + i * 0.12f, -0.09f, -0.29f), new Vector3(0.04f, 0.012f, 0.04f), glass, false, new Vector3(90, 0, 0));

            // Cutting board (left) and spawn area (centre)
            Part(t, "CuttingBoard", PrimitiveType.Cube, new Vector3(-0.5f, 0.01f, -0.02f), new Vector3(0.34f, 0.02f, 0.24f), board, true);
            Part(t, "SpawnArea", PrimitiveType.Cylinder, new Vector3(-0.06f, 0.0012f, -0.03f), new Vector3(0.46f, 0.0005f, 0.36f), spawnMat, false);
            Label(t, "SpawnLabel", "SPAWN AREA", new Vector3(-0.06f, 0.003f, -0.235f), new Vector3(90, 0, 0), 14, new Color(0.25f, 0.45f, 0.6f));
            Label(t, "Sign", "<b>COOKING STATION</b>", new Vector3(0, 0.46f, 0.298f), Vector3.zero, 30, new Color(0.2f, 0.25f, 0.3f));

            var points = new List<Transform>();
            Vector3[] sp =
            {
                new Vector3(-0.2f, 0.07f, -0.12f), new Vector3(-0.06f, 0.07f, -0.12f), new Vector3(0.08f, 0.07f, -0.12f),
                new Vector3(-0.15f, 0.07f, 0.07f), new Vector3(0.02f, 0.07f, 0.07f), new Vector3(-0.5f, 0.09f, -0.02f),
            };
            for (int i = 0; i < sp.Length; i++)
            {
                var p = new GameObject("SpawnPoint_" + i);
                p.transform.SetParent(t, false);
                p.transform.localPosition = sp[i];
                points.Add(p.transform);
            }
            anchor.spawnPoints = points.ToArray();

            // Extra space: prep tables beside the counter
            AddPrepTablesTo(t, wood, marble, metal);

            // Trash bin (left of the counter, on the floor side)
            Part(t, "TrashBin", PrimitiveType.Cylinder, new Vector3(-0.95f, -0.65f, -0.05f), new Vector3(0.3f, 0.25f, 0.3f), bin, false);
            Part(t, "TrashRim", PrimitiveType.Cylinder, new Vector3(-0.95f, -0.398f, -0.05f), new Vector3(0.32f, 0.006f, 0.32f), burnerRing, false);
            var trash = new GameObject("TrashZone");
            trash.transform.SetParent(t, false);
            trash.transform.localPosition = new Vector3(-0.95f, -0.42f, -0.05f);
            var tc = trash.AddComponent<BoxCollider>();
            tc.isTrigger = true; tc.size = new Vector3(0.28f, 0.16f, 0.28f);
            trash.AddComponent<KitchenTrash>();
            Label(t, "TrashLabel", "TRASH", new Vector3(-0.95f, -0.3f, -0.05f), Vector3.zero, 16, Color.white);

            // Light (only if the scene has no directional light)
            bool hasSun = false;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { hasSun = true; break; }
            if (!hasSun)
            {
                var lg = new GameObject("Kitchen Light");
                lg.transform.SetParent(root.transform, false);
                lg.transform.localRotation = Quaternion.Euler(50f, -30f, 0f);
                var light = lg.AddComponent<Light>();
                light.type = LightType.Directional; light.intensity = 1.1f; light.shadows = LightShadows.Soft;
            }

            // Items now land on the counter
            var cm = Object.FindFirstObjectByType<CookingManager>(FindObjectsInactive.Include);
            if (cm != null) { Undo.RecordObject(cm, "Kitchen gravity"); cm.floatingItems = false; EditorUtility.SetDirty(cm); }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeObject = root;
            Debug.Log("[CookingMR] Kitchen built. It is hidden until a mission starts, then placed in front of the player (R key / 'Recenter' button to move it). Save the scene.");
        }

        // ================= Prep tables =================
        [MenuItem("Tools/Cooking MR/5. Add Prep Tables To Existing Kitchen")]
        static void AddPrepTables()
        {
            var anchor = Object.FindFirstObjectByType<KitchenAnchor>(FindObjectsInactive.Include);
            if (anchor == null)
            {
                EditorUtility.DisplayDialog("Cooking MR", "No Kitchen in this scene. Run '2. Build Kitchen Scene' first (it already includes the prep tables).", "OK");
                return;
            }
            Directory.CreateDirectory(Root + "/Materials");
            var parent = anchor.station != null ? anchor.station.transform : anchor.transform;

            // Replace old ones so the menu can be run again safely
            var old = new List<GameObject>();
            foreach (Transform c in parent) if (c.name.StartsWith("PrepTable")) old.Add(c.gameObject);
            foreach (var g in old) Undo.DestroyObjectImmediate(g);

            AddPrepTablesTo(parent, Mat("Wood", "#9C7650", 0.25f, 0f), Mat("CounterTop", "#E6E3DC", 0.55f, 0f), Mat("Metal", "#B8BEC6", 0.75f, 0.85f));
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(anchor.gameObject.scene);
            Debug.Log("[CookingMR] Added PrepTable_Right and PrepTable_Left under the kitchen Station. Move/scale them freely, then save the scene.");
        }

        // Local kitchen space: origin = counter-top surface, +Z away from the player, floor at y = -0.9, counter x = -0.73..0.73
        static void AddPrepTablesTo(Transform station, Material wood, Material top, Material metal)
        {
            // Right: L-shaped return attached to the right end of the counter, reaching toward the player
            BuildTable(station, "PrepTable_Right", new Vector3(1.01f, 0f, -0.21f), new Vector2(0.54f, 1.06f), wood, top, metal);
            // Left: free-standing table in front of the trash bin, on the player's left
            BuildTable(station, "PrepTable_Left", new Vector3(-1.04f, 0f, -0.72f), new Vector2(0.5f, 0.5f), wood, top, metal);
        }

        // 'pos' is the centre of the table TOP surface (y = 0 = same height as the counter)
        static void BuildTable(Transform parent, string name, Vector3 pos, Vector2 size, Material wood, Material top, Material metal)
        {
            var root = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(root, "Add " + name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.isStatic = false;
            var t = root.transform;
            const float floorY = -0.9f, topT = 0.04f;
            float legH = -floorY - topT;
            float lx = size.x / 2f - 0.04f, lz = size.y / 2f - 0.04f;

            Part(t, "Top", PrimitiveType.Cube, new Vector3(0, -topT / 2f, 0), new Vector3(size.x, topT, size.y), top, true);
            Part(t, "Apron", PrimitiveType.Cube, new Vector3(0, -topT - 0.04f, 0), new Vector3(size.x - 0.04f, 0.08f, size.y - 0.04f), wood, false);
            Part(t, "LowerShelf", PrimitiveType.Cube, new Vector3(0, floorY + 0.15f, 0), new Vector3(size.x - 0.06f, 0.02f, size.y - 0.06f), wood, true);
            int i = 0;
            foreach (var sx in new[] { -1f, 1f })
                foreach (var sz in new[] { -1f, 1f })
                    Part(t, "Leg" + i++, PrimitiveType.Cylinder, new Vector3(sx * lx, -topT - legH / 2f, sz * lz), new Vector3(0.035f, legH, 0.035f), metal, false);
            Label(t, "Label", "PREP TABLE", new Vector3(0, 0.002f, -size.y / 2f + 0.05f), new Vector3(90, 0, 0), 12, new Color(0.45f, 0.4f, 0.35f));
        }

        static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, bool keepCollider, Vector3? euler = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            // Cylinder primitive is 2 units tall
            go.transform.localScale = type == PrimitiveType.Cylinder ? new Vector3(scale.x, scale.y * 0.5f, scale.z) : scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            go.isStatic = false; // the kitchen moves to the player at runtime
            return go;
        }

        static void Label(Transform parent, string name, string text, Vector3 pos, Vector3 euler, float size, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = Vector3.one * 0.01f;
            var tmp = go.AddComponent<TMPro.TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = c;
            tmp.alignment = TMPro.TextAlignmentOptions.Center;
            tmp.rectTransform.sizeDelta = new Vector2(80, 10);
        }

        static Material Mat(string name, string hex, float smoothness, float metallic, string emissionHex = null)
        {
            string path = $"{Root}/Materials/Kitchen_{name}.mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetColor("_BaseColor", c);
            m.SetColor("_Color", c);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            if (emissionHex != null && ColorUtility.TryParseHtmlString(emissionHex, out var e))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", e);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        [MenuItem("Tools/Cooking MR/Clear Saved Results")]
        static void ClearResults() { ResultStore.ClearAll(); Debug.Log("[CookingMR] Saved results cleared."); }
    }
}
