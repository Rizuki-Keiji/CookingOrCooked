using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CookingMR
{
    // Spawns items, detects combinations and executes recipes.
    public class CookingManager : MonoBehaviour
    {
        public static CookingManager Instance { get; private set; }

        [Tooltip("A grabbable object (e.g. the Meta '[BuildingBlock] Cube' with Hand Grab) used as base for items without their own prefab. Auto-found if empty.")]
        public GameObject grabTemplate;
        [Tooltip("Items stay where you release them (good for MR without a scanned table). Turn off to use gravity.")]
        public bool floatingItems = true;
        [Tooltip("Ignore combinations for this long after an item spawns")]
        public float spawnGrace = 0.8f;
        [Tooltip("Same pair can't re-open the popup within this time")]
        public float pairCooldown = 1.5f;
        [Tooltip("After picking the right action, finish it with a hand movement (stir, flick, hold, tilt) if the recipe defines one")]
        public bool useGestures = true;
        public enum ActionMode { ChooseInPopup, DoItForReal }
        [Tooltip("ChooseInPopup: touching two items opens the action popup.\nDoItForReal: no popup, the hand movement IS the action (tap egg on pan = crack, pan on burner = cook, tilt over = pour). Mistakes come from doing it badly (spilling, burning, too slow)")]
        public ActionMode actionMode = ActionMode.ChooseInPopup;
        [Tooltip("Optional material for the code-made models and liquids. Empty = copy of the grab template's material")]
        public Material placeholderMaterial;
        [Tooltip("Optional material for liquid surfaces (water, oil, beaten egg, pour streams, puddles). Empty = the CookingMR/Liquid shader")]
        public Material liquidMaterial;

        readonly Dictionary<string, ItemDefinition> items = new Dictionary<string, ItemDefinition>();
        List<RecipeDefinition> recipes = new List<RecipeDefinition>();
        readonly List<CookingItem> live = new List<CookingItem>();
        readonly Dictionary<string, float> lastPairTime = new Dictionary<string, float>();
        readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
        readonly Dictionary<string, ContainerShape> shapeCache = new Dictionary<string, ContainerShape>();
        ActionPopup popup;
        GestureTask gesture;
        float lastNoRecipeMsg;

        public IReadOnlyList<CookingItem> LiveItems => live;

        // Difficulty for the current mission (set by MissionManager)
        int decoyLimit = -1;
        float gestureScale = 1f;
        bool forgiving;

        public void SetDifficulty(MissionDifficulty d)
        {
            decoyLimit = d != null ? d.decoyCount : -1;
            gestureScale = d != null && d.gestureAmountScale > 0 ? d.gestureAmountScale : 1f;
            forgiving = d != null && d.forgiving;
        }

        void Awake()
        {
            Instance = this;
            popup = RuntimeUI.GetOrAdd<ActionPopup>(gameObject);
            gesture = RuntimeUI.GetOrAdd<GestureTask>(gameObject);
        }

        void Update()
        {
            // Put back items that fell off the counter
            var k = KitchenAnchor.Instance;
            if (k == null || !k.IsShown) return;
            float minY = k.CounterTopY - k.fallResetDepth;
            foreach (var it in live)
            {
                if (it == null || it.transform.position.y > minY) continue;
                var rb = it.GetComponent<Rigidbody>();
                Vector3 p = k.FindFreeSpawnPoint();
                if (rb != null) { if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; } rb.position = p; }
                it.transform.position = p;
                MissionManager.Instance?.Hud?.Flash($"{it.DisplayName} fell, put it back on the counter", new Color(0.8f, 0.8f, 0.8f), 2f);
            }
        }

        void Start()
        {
            if (grabTemplate == null) grabTemplate = FindGrabbableInScene();
            if (grabTemplate != null && grabTemplate.scene.IsValid()) grabTemplate.SetActive(false); // scene object used as template: hide it
            if (grabTemplate == null)
                Debug.LogWarning("[CookingMR] No grab template found. Spawned placeholder items will NOT be grabbable. Run Tools > Cooking MR > Setup Scene, or assign a grabbable prefab.");
        }

        static GameObject FindGrabbableInScene()
        {
            GameObject fallback = null;
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (mb == null || mb.GetType().Name != "Grabbable") continue;
                var go = mb.gameObject;
                if (go.GetComponent<MeshFilter>() == null) continue;
                if (go.name.Contains("Cube")) return go;
                if (fallback == null) fallback = go;
            }
            return fallback;
        }

        public void SetContent(IEnumerable<ItemDefinition> itemDefs, List<RecipeDefinition> recipeList)
        {
            items.Clear();
            foreach (var d in itemDefs) if (d != null && !string.IsNullOrEmpty(d.id)) items[d.id] = d;
            recipes = recipeList ?? new List<RecipeDefinition>();

            // Built-in kitchen parts (stove burner...) behave like items
            foreach (var f in FindObjectsByType<KitchenFixture>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                f.Bind(GetItem(f.itemId));
        }

        public ItemDefinition GetItem(string id) => id != null && items.TryGetValue(id, out var d) ? d : null;

        // ---------------- Spawning ----------------
        public CookingItem SpawnItem(ItemDefinition def, Vector3 pos, Quaternion rot)
        {
            if (def == null) return null;
            GameObject go;
            ContainerShape cs = default;
            bool full = def.prefab != null;
            if (full)
            {
                go = Instantiate(def.prefab, pos, rot);
                ItemMeshes.Build(def, out cs); // only for the liquid volume
            }
            else
            {
                if (grabTemplate != null) go = Instantiate(grabTemplate, pos, rot);
                else { go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.transform.SetPositionAndRotation(pos, rot); }
                cs = ApplyPlaceholderLook(go, def);
                go.SetActive(true);
            }

            var rb = RuntimeUI.GetOrAdd<Rigidbody>(go);
            bool floating = floatingItems;
            var kitchen = KitchenAnchor.Instance;
            if (kitchen != null && kitchen.IsShown && kitchen.itemsUseGravity) floating = false;
            if (floating) { rb.isKinematic = true; rb.useGravity = false; }
            else { rb.isKinematic = false; rb.useGravity = true; }
            // Speculative CCD works for both kinematic and dynamic bodies (the grab system toggles kinematic)
            // and stops fast drops/throws from tunnelling through thin surfaces like the stove top.
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (full) EnsureSolidCollider(go);
            else ItemMeshes.AddColliders(go, def, cs, ItemPhysics);
            rb.ResetCenterOfMass(); rb.ResetInertiaTensor();
            // Weight & inertia: real mass, low centre of mass, steadier containers, tamed throws
            RuntimeUI.GetOrAdd<ItemWeight>(go).Setup(rb, def, cs, full);

            var item = RuntimeUI.GetOrAdd<CookingItem>(go);
            item.Init(def);
            item.Shape = cs;
            live.Add(item);

            // Pans and pots get a real-time temperature (hot/cold zones from the burner flame)
            if (def.shape == ItemShape.Pan || def.shape == ItemShape.Pot)
                RuntimeUI.GetOrAdd<PanHeat>(go).Setup(item, cs);

            if (def.fluid != null && def.fluid.Enabled)
            {
                var fluid = go.AddComponent<FluidBody>();
                item.Fluid = fluid;
                fluid.Fill(item, cs, def.fluid, PlaceholderMaterial(go));
                fluid.onMostlySpilled = OnFluidSpilled;
            }
            return item;
        }

        // Most of the liquid ended up outside the container (not while pouring): it's a mistake,
        // and the item goes back to being an empty container (in place, so it stays in your hand).
        void OnFluidSpilled(FluidBody f)
        {
            var item = f != null ? f.Owner : null;
            var mm = MissionManager.Instance;
            if (item == null || mm == null || !mm.InMission) return;
            if (gesture.IsActive && gesture.Tool == item) return;
            var empty = GetItem(item.Definition.fluid.emptyContainerId);
            string n = item.DisplayName;
            if (empty != null) Morph(item, empty);
            if (!mm.IsFreePlay) mm.ReportMistake($"You spilled the {n}");
        }

        // ---------------- Real liquid transfer ----------------
        // Opaque Lit copy (still used by the sink's metal parts and raw-egg droplets)
        public Material LiquidMaterial => PlaceholderMaterial(null);

        // Transparent liquid surface material (CookingMR/Liquid). Falls back to the opaque one if the shader is missing.
        Material s_LiquidMat;
        public Material LiquidSurfaceMaterial
        {
            get
            {
                if (liquidMaterial != null) return liquidMaterial;
                if (s_LiquidMat == null)
                {
                    var sh = Shader.Find("CookingMR/Liquid");
                    if (sh != null && sh.isSupported) s_LiquidMat = new Material(sh) { name = "CookingLiquid" };
                    else Debug.LogWarning("[CookingMR] Shader 'CookingMR/Liquid' not found or unsupported, liquids use the opaque placeholder.");
                }
                return s_LiquidMat != null ? s_LiquidMat : PlaceholderMaterial(null);
            }
        }

        // Inner volume of any item (cached per shape + size)
        public ContainerShape ShapeOf(ItemDefinition def)
        {
            if (def == null) return default;
            string key = def.shape + "_" + def.size.ToString("F3");
            if (!shapeCache.TryGetValue(key, out var cs))
            {
                var mesh = ItemMeshes.Build(def, out cs);
                meshCache[key] = mesh; shapeCache[key] = cs;
            }
            return cs;
        }

        // An empty container receiving liquid gets an (empty) liquid volume
        public FluidBody AddEmptyLiquid(CookingItem item, FluidSettings like)
        {
            if (item == null || item.IsFixture || item.Definition == null || like == null) return null;
            var cs = ShapeOf(item.Definition);
            if (!cs.isContainer) return null;
            var st = new FluidSettings { preset = like.preset, color = like.color, yolkColor = like.yolkColor, droplets = like.droplets,
                dropletRadius = like.dropletRadius, viscosity = like.viscosity, cohesion = Mathf.Min(like.cohesion, 0.55f), yolk = false,
                emptyContainerId = null, spillFraction = like.spillFraction, startFill = 0f };
            if (st.preset == FluidPreset.RawEgg) st.preset = FluidPreset.Custom;
            var fl = item.gameObject.AddComponent<FluidBody>();
            item.Fluid = fl;
            fl.Fill(item, cs, st, PlaceholderMaterial(item.gameObject), 0f);
            fl.onMostlySpilled = OnFluidSpilled;
            return fl;
        }

        // Called whenever a container's liquid level changes: fill rules (cup -> cup of water, pot of rice -> rice + water ...)
        // and emptied containers going back to their empty item.
        public void OnLiquidChanged(CookingItem item, FluidBody fl)
        {
            if (item == null || fl == null || item.IsFixture || item.Definition == null) return;
            if (gesture.IsActive && (gesture.Tool == item || gesture.Target == item)) return; // the recipe gesture decides
            var mm = MissionManager.Instance;
            if (mm == null || !mm.InMission) return;
            float frac = fl.FillFraction;
            foreach (var rule in DefaultCookingContent.LiquidRules())
            {
                if (rule.container != item.Id || rule.liquid != fl.Preset || frac < rule.minFill) continue;
                var def = GetItem(rule.result);
                if (def == null) continue;
                Morph(item, def);
                if (!string.IsNullOrEmpty(rule.action)) mm.ReportAction(rule.action, rule.result);
                return;
            }
            var own = item.Definition.fluid;
            if (own != null && own.Enabled && !string.IsNullOrEmpty(own.emptyContainerId) && fl.PouredOut > 0f && frac < 0.04f)
            {
                var empty = GetItem(own.emptyContainerId);
                if (empty != null) Morph(item, empty);
            }
        }

        // Turns an item into another item IN PLACE (same object, so a held cup stays in your hand).
        // Different shape/size/look = replaced by a new item at the same spot.
        public CookingItem Morph(CookingItem item, ItemDefinition def)
        {
            if (item == null || def == null) return item;
            var old = item.Definition;
            bool same = old != null && old.shape == def.shape && old.size == def.size && old.prefab == def.prefab && old.model == def.model && old.food == def.food;
            if (!same)
            {
                Vector3 p = item.transform.position; Quaternion r = item.transform.rotation;
                DestroyItem(item);
                return SpawnItem(def, p, r);
            }
            item.Init(def);
            if (def.prefab == null)
            {
                var mr = item.GetComponent<MeshRenderer>();
                if (mr != null && mr.enabled) { SetColor(mr, 0, def.color, def.smoothness, def.metallic); SetColor(mr, 1, def.secondaryColor, 0.3f, 0f); }
                if (item.FoodRenderer != null) { SetColor(item.FoodRenderer, 0, def.foodColor, 0.5f, 0f); SetColor(item.FoodRenderer, 1, def.foodSecondaryColor, 0.75f, 0f); }
            }
            if (item.Fluid != null)
            {
                item.Fluid.SetEmptyContainer(def.fluid != null && def.fluid.Enabled ? def.fluid.emptyContainerId : null);
                item.Fluid.ResetSpill();
            }
            CookingAudio.Play(Sfx.Spawn, item.transform.position, 0.3f);
            return item;
        }

        static PhysicsMaterial s_ItemPhysics;
        static PhysicsMaterial ItemPhysics
        {
            get
            {
                if (s_ItemPhysics == null)
                    s_ItemPhysics = new PhysicsMaterial("CookingItem") { dynamicFriction = 0.9f, staticFriction = 1f, bounciness = 0f,
                        frictionCombine = PhysicsMaterialCombine.Maximum, bounceCombine = PhysicsMaterialCombine.Minimum };
                return s_ItemPhysics;
            }
        }

        Material s_BaseMat;
        Material PlaceholderMaterial(GameObject fallbackSource)
        {
            if (placeholderMaterial != null) return placeholderMaterial;
            if (s_BaseMat != null) return s_BaseMat;
            Material src = null;
            if (grabTemplate != null) { var r = grabTemplate.GetComponent<MeshRenderer>(); if (r != null) src = r.sharedMaterial; }
            if (src == null && fallbackSource != null) { var r = fallbackSource.GetComponent<MeshRenderer>(); if (r != null) src = r.sharedMaterial; }
            if (src != null) s_BaseMat = new Material(src) { name = "CookingPlaceholder" };
            else
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                if (sh != null) s_BaseMat = new Material(sh) { name = "CookingPlaceholder" };
            }
            return s_BaseMat;
        }

        // For full prefabs without their own (non-trigger) colliders: a box around the renderers.
        void EnsureSolidCollider(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                if (c != null && !c.isTrigger && c.gameObject.name != "CombineZone")
                {
                    if (c.sharedMaterial == null) c.sharedMaterial = ItemPhysics;
                    return;
                }
            Bounds wb = new Bounds(go.transform.position, Vector3.one * 0.05f);
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (first) { wb = r.bounds; first = false; } else wb.Encapsulate(r.bounds);
            }
            var bc = go.AddComponent<BoxCollider>();
            Vector3 ls = go.transform.lossyScale;
            bc.center = go.transform.InverseTransformPoint(wb.center);
            bc.size = new Vector3(wb.size.x / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), wb.size.y / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), wb.size.z / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));
            bc.isTrigger = false;
            bc.sharedMaterial = ItemPhysics;
        }

        // Code-made model (or your 'Model'), real size (scale 1), 2 colours, cooked food inside.
        ContainerShape ApplyPlaceholderLook(GameObject go, ItemDefinition def)
        {
            string key = def.shape + "_" + def.size.ToString("F3");
            if (!meshCache.TryGetValue(key, out var mesh))
            {
                mesh = ItemMeshes.Build(def, out var built);
                meshCache[key] = mesh; shapeCache[key] = built;
            }
            var cs = shapeCache[key];

            go.transform.localScale = Vector3.one;
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) mf = go.AddComponent<MeshFilter>();
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) mr = go.AddComponent<MeshRenderer>();
            var mat = PlaceholderMaterial(go);
            mf.sharedMesh = mesh;
            if (mat != null) mr.sharedMaterials = new[] { mat, mat };
            SetColor(mr, 0, def.color, def.smoothness, def.metallic);
            SetColor(mr, 1, def.secondaryColor, 0.3f, 0f);

            // The grab template's trigger box (grab detection) follows the model
            foreach (var box in go.GetComponents<BoxCollider>())
                if (box.isTrigger) { box.center = mesh.bounds.center; box.size = mesh.bounds.size + Vector3.one * 0.01f; }
            foreach (var c in go.GetComponents<Collider>())
                if (!c.isTrigger) DestroyImmediate(c); // removed immediately, before grab components cache it; the old unit-cube solid; real colliders are added under "Solids"

            if (def.model != null)
            {
                mr.enabled = false;
                var m = Instantiate(def.model, go.transform);
                m.name = "Model";
                m.transform.localPosition = Vector3.zero; m.transform.localRotation = Quaternion.identity;
                foreach (var c in m.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c); // visual only (immediate: never cached by grab components)
                foreach (var r in m.GetComponentsInChildren<Rigidbody>(true)) Destroy(r);
            }

            if (def.food != FoodLook.None)
            {
                string fk = "food_" + def.food + "_" + cs.floorRadius.ToString("F3");
                if (!meshCache.TryGetValue(fk, out var fm)) { fm = ItemMeshes.BuildFood(def.food, Mathf.Max(0.03f, cs.isContainer ? cs.floorRadius : def.size.x * 0.5f)); meshCache[fk] = fm; }
                var food = new GameObject("Food");
                food.layer = go.layer;
                food.transform.SetParent(go.transform, false);
                food.transform.localPosition = new Vector3(0, cs.isContainer ? cs.floorY + 0.001f : def.size.y * 0.5f, 0);
                food.AddComponent<MeshFilter>().sharedMesh = fm;
                var fr = food.AddComponent<MeshRenderer>();
                if (mat != null) fr.sharedMaterials = new[] { mat, mat };
                SetColor(fr, 0, def.foodColor, 0.5f, 0f);
                SetColor(fr, 1, def.foodSecondaryColor, 0.75f, 0f);
                var item = go.GetComponent<CookingItem>();
                if (item == null) item = go.AddComponent<CookingItem>();
                item.FoodRenderer = fr;
                FoodDoneness.For(item);                                           // browning overlay + burns over time on a hot pan
                if (def.shape == ItemShape.Pan) RuntimeUI.GetOrAdd<PanFlip>(go);  // physical flipping (toss it with a flick)
            }
            return cs;
        }

        static void SetColor(Renderer r, int index, Color c, float smooth, float metal)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block, index);
            block.SetColor("_BaseColor", c); block.SetColor("_Color", c);
            block.SetFloat("_Smoothness", smooth); block.SetFloat("_Glossiness", smooth); block.SetFloat("_Metallic", metal);
            r.SetPropertyBlock(block, index);
        }

        public void DestroyItem(CookingItem item)
        {
            if (item == null || item.IsFixture) return;
            live.Remove(item);
            Destroy(item.gameObject);
        }

        public void ClearAll()
        {
            popup.Hide();
            gesture.Cancel(false);
            foreach (var i in live.ToArray()) if (i != null) Destroy(i.gameObject);
            live.Clear();
            lastPairTime.Clear();
        }

        // ---------------- Combining ----------------
        static string PairKey(CookingItem a, CookingItem b)
        {
            int x = a.GetInstanceID(), y = b.GetInstanceID();
            return x < y ? x + "_" + y : y + "_" + x;
        }

        static bool Matches(RecipeDefinition r, string a, string b) =>
            (r.itemA == a && r.itemB == b) || (r.itemA == b && r.itemB == a);

        static CookingItem ActualBurner(CookingItem burnerItem, CookingItem other)
        {
            if (burnerItem == null || other == null || !burnerItem.IsFixture || burnerItem.GetComponent<StoveBurner>() == null || other.IsFixture) return burnerItem;
            var sb = StoveBurner.Under(other.transform.position, 0.05f);
            var si = sb != null ? sb.GetComponent<CookingItem>() : null;
            return si != null ? si : burnerItem;
        }

        public void OnItemsTouched(CookingItem a, CookingItem b)
        {
            if (MissionManager.Instance == null || !MissionManager.Instance.InMission) return;
            if (popup.IsOpen || gesture.IsActive) return;
            if (Time.time - a.SpawnTime < spawnGrace || Time.time - b.SpawnTime < spawnGrace) return;
            // The burners sit close together, so a pan can brush the edge of a neighbour's trigger first.
            // Always pair it with the burner it is actually sitting on (the one heating it).
            a = ActualBurner(a, b); b = ActualBurner(b, a);
            string key = PairKey(a, b);
            if (lastPairTime.TryGetValue(key, out float t) && Time.time - t < pairCooldown) return;
            lastPairTime[key] = Time.time;
            if (WokToss.Handles(a, b)) return; // wok of rice on the burner: the toss handles it

            var matches = recipes.Where(r => Matches(r, a.Id, b.Id)).ToList();
            if (matches.Count == 0)
            {
                if (Time.time - lastNoRecipeMsg > 2f)
                {
                    lastNoRecipeMsg = Time.time;
                    MissionManager.Instance.Hud?.Flash($"Nothing to do with {a.DisplayName} + {b.DisplayName}", new Color(1f, 0.85f, 0.4f));
                }
                return;
            }

            if (UtensilHygiene.Blocks(a, b, matches)) return; // dirty utensil: wash it in the sink first

            var options = new List<string>();
            foreach (var r in matches) if (!options.Contains(r.action)) options.Add(r.action);
            int maxDecoys = decoyLimit < 0 ? 3 : decoyLimit;
            int decoys = 0;
            foreach (var r in matches)
                if (r.decoyActions != null)
                    foreach (var d in r.decoyActions)
                        if (decoys < maxDecoys && !string.IsNullOrEmpty(d) && !options.Contains(d) && options.Count < 4) { options.Add(d); decoys++; }
            // shuffle so the right answer isn't always first
            for (int i = options.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (options[i], options[j]) = (options[j], options[i]); }

            if (actionMode == ActionMode.DoItForReal)
            {
                // No popup: start the right action's hand movement straight away
                var direct = matches.FirstOrDefault(r => r.gesture != CookGesture.None) ?? matches[0];
                Execute(a, b, direct.action, matches);
                return;
            }
            popup.Show(a, b, options, choice => Execute(a, b, choice, matches));
        }

        void Execute(CookingItem a, CookingItem b, string choice, List<RecipeDefinition> matches)
        {
            if (a == null || b == null) return;
            var recipe = matches.FirstOrDefault(r => r.action == choice);
            if (recipe == null)
            {
                // Wrong action: if the recipe says so, the food is ruined (e.g. becomes sludge)
                var ruinable = forgiving ? null : matches.FirstOrDefault(r => r.failOnWrongAction && !string.IsNullOrEmpty(r.failResultItem));
                if (ruinable != null)
                {
                    CookingItem ra = ruinable.itemA == a.Id ? a : b;
                    Ruin(ra, ra == a ? b : a, ruinable, $"'{choice}' was wrong");
                    return;
                }
                MissionManager.Instance.ReportMistake($"'{choice}' doesn't work for {a.DisplayName} + {b.DisplayName}");
                return;
            }

            CookingItem itemA = recipe.itemA == a.Id ? a : b;
            CookingItem itemB = itemA == a ? b : a;

            if (useGestures && recipe.gesture != CookGesture.None)
            {
                CookingItem tool = PickTool(recipe, itemA, itemB);
                CookingItem other = tool == itemA ? itemB : itemA;
                System.Action<string> onFail = null;
                if (!forgiving && recipe.failOnGestureTimeout && !string.IsNullOrEmpty(recipe.failResultItem))
                    onFail = reason => Ruin(itemA, itemB, recipe, $"{recipe.action} {reason}");
                gesture.Begin(tool, other, recipe, () =>
                {
                    var pieces = recipe.gesture == CookGesture.Chop ? gesture.LastChopPieces : null;
                    var res = Complete(itemA, itemB, recipe, recipe.gesture == CookGesture.Cook && gesture.LastOvercooked);
                    if (pieces != null) AttachChopPieces(res, pieces);
                    if (gesture.LastDropValid) PlaceDroppedFood(res, gesture.LastDropPosition, gesture.LastDropRotation);
                }, onFail, gestureScale);
                return;
            }
            Complete(itemA, itemB, recipe);
        }

        static CookingItem PickTool(RecipeDefinition r, CookingItem itemA, CookingItem itemB)
        {
            if (!string.IsNullOrEmpty(r.toolItem))
            {
                if (itemA.Id == r.toolItem) return itemA;
                if (itemB.Id == r.toolItem) return itemB;
            }
            if (itemA.IsFixture) return itemB;
            if (itemB.IsFixture) return itemA;
            if (!r.consumeB && r.consumeA) return itemB;
            return itemA;
        }

        // The food is ruined: consumed items are replaced by the recipe's fail item (e.g. sludge)
        void Ruin(CookingItem itemA, CookingItem itemB, RecipeDefinition recipe, string reason)
        {
            var mm = MissionManager.Instance;
            if (itemA == null || itemB == null || mm == null || !mm.InMission) return;
            popup.Hide();
            Vector3 pos = (recipe.consumeB && !itemB.IsFixture) ? itemB.transform.position : itemA.transform.position;
            if (itemB.IsFixture) pos = itemA.transform.position;
            if (recipe.consumeA) DestroyItem(itemA);
            if (recipe.consumeB) DestroyItem(itemB);
            var failDef = GetItem(recipe.failResultItem);
            if (failDef != null) SpawnItem(failDef, pos + Vector3.up * 0.03f, Quaternion.identity);
            else Debug.LogWarning($"[CookingMR] Fail item '{recipe.failResultItem}' is not in the item list.");
            mm.ReportRuined(recipe.failResultItem, failDef != null ? failDef.displayName : recipe.failResultItem, reason);
        }

        // The real cut pieces stay visible: they become the look of the result item (e.g. sliced shallot)
        void AttachChopPieces(CookingItem res, GameObject pieces)
        {
            if (pieces == null) return;
            if (res == null) { Destroy(pieces); return; }
            foreach (var r in res.GetComponentsInChildren<Renderer>())
                if (r.GetComponent<TMPro.TMP_Text>() == null) r.enabled = false;
            pieces.transform.SetParent(res.transform, true);
        }

        CookingItem Complete(CookingItem itemA, CookingItem itemB, RecipeDefinition recipe, bool overcooked = false)
        {
            if (itemA == null || itemB == null || MissionManager.Instance == null || !MissionManager.Instance.InMission) return null;
            string hygA = itemA.Id, hygB = itemB.Id; // for UtensilHygiene (consumed items are destroyed below)
            // The result appears where the consumed "container" was (B usually is the bowl/pan)
            Vector3 pos = recipe.consumeB ? itemB.transform.position : itemA.transform.position;
            if (recipe.consumeA && recipe.consumeB) pos = itemB.transform.position;
            Quaternion rot = Quaternion.identity;
            // Keep the pan's temperature when the item is swapped for the result (e.g. egg in pan -> fried egg)
            PanHeat oldHeat = null;
            if (recipe.consumeB && !itemB.IsFixture) oldHeat = itemB.GetComponent<PanHeat>();
            if (oldHeat == null && recipe.consumeA && !itemA.IsFixture) oldHeat = itemA.GetComponent<PanHeat>();
            float[] keptTemps = oldHeat != null && oldHeat.Temps != null ? (float[])oldHeat.Temps.Clone() : null;
            // Cloudy rice water stays cloudy when the pot is swapped for the next step
            float keptCloud = 0f;
            if (recipe.consumeA && itemA.Fluid != null) keptCloud = Mathf.Max(keptCloud, itemA.Fluid.Cloudiness);
            if (recipe.consumeB && itemB.Fluid != null) keptCloud = Mathf.Max(keptCloud, itemB.Fluid.Cloudiness);

            if (recipe.consumeA) DestroyItem(itemA);
            if (recipe.consumeB) DestroyItem(itemB);

            string resultId = overcooked && !string.IsNullOrEmpty(recipe.overcookedResultItem) && GetItem(recipe.overcookedResultItem) != null ? recipe.overcookedResultItem : recipe.resultItem;
            var resultDef = GetItem(resultId);
            CookingItem res = null;
            if (resultDef != null)
            {
                if (!recipe.consumeA && !recipe.consumeB) pos += Vector3.up * 0.1f;
                res = SpawnItem(resultDef, pos, rot);
                var newHeat = res != null ? res.GetComponent<PanHeat>() : null;
                if (newHeat != null && keptTemps != null && newHeat.Temps != null && newHeat.Temps.Length == keptTemps.Length)
                    System.Array.Copy(keptTemps, newHeat.Temps, keptTemps.Length);
                if (overcooked && res != null && resultId == recipe.resultItem) { res.SetCookTint(gesture.overcookColor, 0.75f); res.SetDoneness(1f, 0.45f); } // browned
                if (res != null && res.Fluid != null && keptCloud > 0f) res.Fluid.SetCloudiness(keptCloud);
            }

            // Overcooked food still counts for the step (edible), but costs a mistake
            MissionManager.Instance.ReportAction(recipe.action, recipe.resultItem);
            if (overcooked) MissionManager.Instance.ReportMistake($"{resultDef?.displayName ?? recipe.resultItem} is overcooked");

            // e.g. hand the centong back after plating the rice
            var extra = GetItem(recipe.alsoSpawnItem);
            if (extra != null && MissionManager.Instance.InMission)
            {
                var k = KitchenAnchor.Instance;
                Vector3 ep = k != null && k.IsShown ? k.FindFreeSpawnPoint() : pos + Vector3.right * 0.15f + Vector3.up * 0.05f;
                var extraItem = SpawnItem(extra, ep, Quaternion.identity);
                UtensilHygiene.MarkDirty(extraItem, recipe.resultItem); // e.g. the centong comes back dirty after plating
            }
            UtensilHygiene.AfterRecipe(recipe.consumeA ? null : itemA, recipe.consumeB ? null : itemB, hygA, hygB);
            return res;
        }

        // Real plating: the served food sits where it actually fell on the plate (kept away from the edge)
        void PlaceDroppedFood(CookingItem res, Vector3 worldPos, Quaternion worldRot)
        {
            if (res == null || res.FoodRenderer == null || res.Definition == null) return;
            var ft = res.FoodRenderer.transform;
            Vector3 lp = res.transform.InverseTransformPoint(worldPos);
            float maxOff = Mathf.Max(0f, Mathf.Min(res.Definition.size.x, res.Definition.size.z) * 0.5f * 0.45f);
            Vector2 xz = Vector2.ClampMagnitude(new Vector2(lp.x, lp.z), maxOff);
            ft.localPosition = new Vector3(xz.x, ft.localPosition.y, xz.y);
            float yaw = (Quaternion.Inverse(res.transform.rotation) * worldRot).eulerAngles.y;
            ft.localRotation = Quaternion.Euler(0f, yaw, 0f);
        }

        // Spatula: the food was lifted out of the pan and slid onto an empty plate with no plating step running.
        // Runs the pan's own plating recipe (pan + plate, Tilt) as if it had been slid off the pan.
        public bool ServeFromSpatula(CookingItem pan, CookingItem plate, Vector3 worldPos, Quaternion worldRot)
        {
            if (pan == null || plate == null) return false;
            var r = recipes.FirstOrDefault(x => x != null && x.gesture == CookGesture.Tilt && Matches(x, pan.Id, plate.Id));
            if (r == null) return false;
            CookingItem itemA = r.itemA == pan.Id ? pan : plate;
            CookingItem itemB = itemA == pan ? plate : pan;
            if (popup != null) popup.Hide();
            if (pan.FoodRenderer != null) pan.FoodRenderer.enabled = true;
            var res = Complete(itemA, itemB, r);
            if (res != null) PlaceDroppedFood(res, worldPos, worldRot);
            return true;
        }

        // A tossed (flipped) piece of food missed the pan and landed somewhere else: the pan is empty now.
        public void FoodLostFromPan(CookingItem tool, string how = "flipped")
        {
            if (tool == null) return;
            ItemDefinition empty = tool.Definition != null && tool.Definition.shape == ItemShape.Pot ? GetItem("pot") : GetItem("pan");
            string food = tool.DisplayName;
            if (empty != null) Morph(tool, empty);
            var mm = MissionManager.Instance;
            MessTracker.AddDroppedFood();
            if (mm != null && mm.InMission) mm.ReportMistake(how == "slid"
                ? $"The {food} slid out of the pan. Keep the pan level unless you're sliding it onto the plate"
                : $"The {food} flew out of the pan when you flipped it. Toss a little gentler and keep the pan under it");
        }

        // Real plating: the food fell somewhere other than the plate. It's lost (a mistake) and the tool is empty again.
        public void FoodDropped(CookingItem tool, CookingItem target, RecipeDefinition recipe)
        {
            var mm = MissionManager.Instance;
            if (tool == null || recipe == null || mm == null || !mm.InMission) return;
            string food = tool.DisplayName, plate = target != null ? target.DisplayName : "plate";
            ItemDefinition empty = null;
            if (!string.IsNullOrEmpty(recipe.alsoSpawnItem)) empty = GetItem(recipe.alsoSpawnItem);       // centong + rice -> centong
            if (empty == null && tool.Definition != null && tool.Definition.shape == ItemShape.Pan) empty = GetItem("pan");
            if (empty == null && tool.Definition != null && tool.Definition.shape == ItemShape.Pot) empty = GetItem("pot");
            if (empty != null) Morph(tool, empty);
            else if (tool.FoodRenderer != null) tool.FoodRenderer.enabled = true; // nothing to swap to: keep the food (no soft lock)
            MessTracker.AddDroppedFood();
            mm.ReportMistake($"The food from the {food} missed the {plate} and fell. Make it again and slide it onto the {plate}");
                }
    }
}
