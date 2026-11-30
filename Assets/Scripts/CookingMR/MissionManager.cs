using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CookingMR
{
    // Game flow: menu button -> StartMission -> objectives/timer on HUD -> spawn & cook -> result overlay (+ saved).
    [DefaultExecutionOrder(-50)]
    public class MissionManager : MonoBehaviour
    {
        public static MissionManager Instance { get; private set; }

        [Header("Content (empty = built-in sample content)")]
        [Tooltip("Your item assets. Built-in items with ids not in this list (e.g. 'sludge') are added automatically")]
        public List<ItemDefinition> items = new List<ItemDefinition>();
        [Tooltip("Your mission assets. A mission with Menu Index N replaces menu slot N; slots you don't fill use the built-in mission/placeholder")]
        public List<MissionDefinition> missions = new List<MissionDefinition>();
        [Tooltip("Also load every MissionDefinition inside a Resources/CookingMR/Missions folder")]
        public bool loadMissionsFromResources = true;

        // Final slot table: index = menu button number
        readonly List<MissionDefinition> slots = new List<MissionDefinition>();
        public IReadOnlyList<MissionDefinition> Slots => slots;

        [Header("Menu wiring")]
        [Tooltip("UI Buttons named <prefix><index> start that mission")]
        public string missionButtonPrefix = "Mission_";
        public MenuSensor menuSensor;

        [Header("Test objects")]
        [Tooltip("Hides leftover test objects named 'egg...' and 'Cube' at start (the game starts empty)")]
        public bool hideTestObjectsOnStart = true;

        bool active, ending;
        public bool InMission => active && !ending;
        public bool IsFreePlay => active && current != null && current.freePlay;
        public const int FreePlayIndex = -2;
        MissionDefinition freePlayMission;
        [Header("Free play")]
        [Tooltip("Adds a 'Free Play' entry to the mission list (a copy of the last mission button)")]
        public bool addFreePlayButton = true;
        [Tooltip("Optional: your own free play mission asset (tick 'Free Play' on it). Empty = every item and recipe")]
        public MissionDefinition freePlayOverride;
        public QuestHUD Hud { get; private set; }
        public int CurrentMissionIndex { get; private set; } = -1;

        GhostReplay ghost;
        SeasoningSystem seasoning;
        SteamSmokeSystem steamSmoke;
        CookingManager cooking;
        SpawnMenu spawnMenu;
        ResultOverlay resultOverlay;

        MissionDefinition current;
        float startTime;
        int objectiveIndex;
        int[] progress;
        float[] completedAt;
        int mistakes;
        readonly List<string> log = new List<string>();

        void Awake()
        {
            Instance = this;
            RuntimeUI.GetOrAdd<HandTouchInput>(gameObject);
            cooking = RuntimeUI.GetOrAdd<CookingManager>(gameObject);
            spawnMenu = RuntimeUI.GetOrAdd<SpawnMenu>(gameObject);
            Hud = RuntimeUI.GetOrAdd<QuestHUD>(gameObject);
            resultOverlay = RuntimeUI.GetOrAdd<ResultOverlay>(gameObject);
            RuntimeUI.GetOrAdd<CookingAudio>(gameObject); // placeholder sounds; drop your own clips on this component
            RuntimeUI.GetOrAdd<CleaningSystem>(gameObject);   // mop + sponge wipe up puddles
            seasoning = RuntimeUI.GetOrAdd<SeasoningSystem>(gameObject); // salt/pepper add up, taste test at the end
            RuntimeUI.GetOrAdd<OilHeatSystem>(gameObject);    // oil shimmer / smoke / spatter
            steamSmoke = RuntimeUI.GetOrAdd<SteamSmokeSystem>(gameObject); // steam fog + burning-food smoke warning
            RuntimeUI.GetOrAdd<SpatulaSystem>(gameObject);    // spatula: flip / toss / plate for every pan food
            RuntimeUI.GetOrAdd<WokToss>(gameObject);          // nasi goreng wok toss skill
            ghost = RuntimeUI.GetOrAdd<GhostReplay>(gameObject); // records runs, replays the best one as a ghost chef
            RuntimeUI.GetOrAdd<SettingsMenu>(gameObject);     // menu > Option: name, left-handed, seated, text size, fog, reset

            BuildContent();
            if (menuSensor == null) menuSensor = FindFirstObjectByType<MenuSensor>(FindObjectsInactive.Include);
        }

        void Start()
        {
            WireMenuButtons();
            AddExtraMissionButtons();
            if (addFreePlayButton) AddFreePlayButton();
            if (hideTestObjectsOnStart) HideTestObjects();
        }

        // ---------------- Content ----------------
        void BuildContent()
        {
            // Items: yours first, then any built-in item whose id you don't have yet
            var merged = new List<ItemDefinition>();
            var ids = new HashSet<string>();
            foreach (var i in items) if (i != null && !string.IsNullOrEmpty(i.id) && ids.Add(i.id)) merged.Add(i);
            foreach (var i in DefaultCookingContent.Items()) if (ids.Add(i.id)) merged.Add(i);
            items = merged;

            // Missions: built-in slots, then Resources, then the Inspector list (later wins)
            slots.Clear();
            foreach (var m in DefaultCookingContent.Missions()) Put(m, m.menuIndex);
            if (loadMissionsFromResources)
                foreach (var m in Resources.LoadAll<MissionDefinition>("CookingMR/Missions")) if (m != null && m.menuIndex >= 0) Put(m, m.menuIndex);
            for (int i = 0; i < missions.Count; i++) if (missions[i] != null) Put(missions[i], missions[i].menuIndex >= 0 ? missions[i].menuIndex : i);
        }

        void Put(MissionDefinition m, int index)
        {
            if (index < 0) return;
            while (slots.Count <= index) slots.Add(null);
            // A locked placeholder asset never hides a playable mission that already fills the slot (e.g. built-in Mission 2)
            if (m != null && m.locked && slots[index] != null && !slots[index].locked) return;
            slots[index] = m;
        }

        public int ObjectiveIndex => objectiveIndex;
        public int ObjectiveCount => current != null && current.objectives != null ? current.objectives.Count : 0;

        // Settings > Reset kitchen: start the current mission (or free play) again from an empty table. Not recorded.
        public void RestartCurrent()
        {
            if (!active || current == null) return;
            int idx = CurrentMissionIndex; bool fp = current.freePlay;
            StopAllCoroutines();
            if (ghost != null) ghost.StopAll();
            active = false; ending = false;
            if (fp) StartFreePlay(false); else StartMission(idx);
        }

        public MissionDefinition MissionAt(int index) => index >= 0 && index < slots.Count ? slots[index] : null;

        void WireMenuButtons()
        {
            int wired = 0;
            foreach (var b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (b.name == "Yes_Button" || b.name == "No_Button") { WireExitButton(b); continue; }
                if (!b.name.StartsWith(missionButtonPrefix)) continue;
                if (!int.TryParse(b.name.Substring(missionButtonPrefix.Length), out int idx)) continue;
                // FIX: poke-safe press instead of Button.onClick (see MissionMenuButton)
                var mb = RuntimeUI.GetOrAdd<MissionMenuButton>(b.gameObject);
                mb.missionIndex = idx;
                mb.onPress = StartMission;
                var m = MissionAt(idx);
                if (m != null && !string.IsNullOrEmpty(m.menuLabel))
                {
                    var label = b.GetComponentInChildren<TMPro.TMP_Text>(true);
                    if (label != null) label.text = m.menuLabel;
                }
                wired++;
            }
            Debug.Log($"[CookingMR] Wired {wired} mission buttons, {slots.Count} mission slots.");
        }

        // Missions without a menu button yet (e.g. Mission 5: Nasi Goreng) get a copy of the last mission button
        void AddExtraMissionButtons()
        {
            UnityEngine.UI.Button last = null, prev = null; int lastIdx = -1;
            var all = FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var b in all)
            {
                if (!b.name.StartsWith(missionButtonPrefix)) continue;
                if (int.TryParse(b.name.Substring(missionButtonPrefix.Length), out int i) && i > lastIdx) { lastIdx = i; last = b; }
            }
            if (last == null) return;
            foreach (var b in all)
                if (b.name == missionButtonPrefix + (lastIdx - 1) && b.transform.parent == last.transform.parent) prev = b;
            var snapper = last.GetComponentInParent<LevelSnapScroller>(true);
            for (int idx = lastIdx + 1; idx < slots.Count; idx++)
            {
                var m = slots[idx];
                if (m == null || m.locked) continue;
                var clone = Instantiate(last.gameObject, last.transform.parent);
                clone.name = missionButtonPrefix + idx;
                clone.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
                var crt = clone.transform as RectTransform; var lrt = last.transform as RectTransform; var prt = prev != null ? prev.transform as RectTransform : null;
                if (crt != null && lrt != null && prt != null && last.transform.parent.GetComponent<UnityEngine.UI.LayoutGroup>() == null)
                    crt.anchoredPosition = lrt.anchoredPosition + (lrt.anchoredPosition - prt.anchoredPosition);
                var btn = clone.GetComponent<UnityEngine.UI.Button>();
                if (btn != null) btn.onClick.RemoveAllListeners();
                var mb = RuntimeUI.GetOrAdd<MissionMenuButton>(clone);
                mb.missionIndex = idx;
                mb.onPress = StartMission;
                string label = !string.IsNullOrEmpty(m.menuLabel) ? m.menuLabel : m.missionName;
                foreach (var t in clone.GetComponentsInChildren<TMPro.TMP_Text>(true)) t.text = label;
                var cg = clone.GetComponent<CanvasGroup>();
                if (snapper != null && cg != null)
                {
                    var list = new List<CanvasGroup>(snapper.levelItems ?? new CanvasGroup[0]);
                    list.Add(cg);
                    snapper.levelItems = list.ToArray();
                }
                prev = last; last = clone.GetComponent<UnityEngine.UI.Button>();
                if (last == null) break;
            }
        }

        // Clones the last mission button into the same scrolling list and makes it start Free Play
        void AddFreePlayButton()
        {
            UnityEngine.UI.Button last = null; int lastIdx = -1;
            foreach (var b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!b.name.StartsWith(missionButtonPrefix)) continue;
                if (int.TryParse(b.name.Substring(missionButtonPrefix.Length), out int i) && i > lastIdx) { lastIdx = i; last = b; }
            }
            if (last == null) { Debug.Log("[CookingMR] No mission buttons found; Free Play is on the Y key only."); return; }
            // Collect the mission buttons by index (Mission_0 = Tutorial, Mission_1.. = missions)
            var byIdx = new SortedDictionary<int, RectTransform>();
            foreach (var b in FindObjectsByType<UnityEngine.UI.Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (b.name.StartsWith(missionButtonPrefix) && int.TryParse(b.name.Substring(missionButtonPrefix.Length), out int k) && b.transform.parent == last.transform.parent)
                    byIdx[k] = b.transform as RectTransform;
            var parent = last.transform.parent;
            var clone = Instantiate(last.gameObject, parent);
            clone.name = "FreePlay_Button";
            // Menu order: Tutorial, Free Play, then the Missions
            byIdx.TryGetValue(0, out var tutorialRt);
            int sib = tutorialRt != null ? tutorialRt.GetSiblingIndex() + 1 : 0;
            clone.transform.SetSiblingIndex(sib);
            if (parent != null && parent.GetComponent<UnityEngine.UI.LayoutGroup>() == null && byIdx.Count >= 2)
            {
                // No layout group: Free Play takes Mission_1's spot and every mission moves one step down
                var keys = new List<int>(byIdx.Keys);
                var step = byIdx[keys[1]].anchoredPosition - byIdx[keys[0]].anchoredPosition;
                var c = clone.transform as RectTransform;
                if (c != null) c.anchoredPosition = byIdx[keys[0]].anchoredPosition + step;
                for (int q = 1; q < keys.Count; q++) byIdx[keys[q]].anchoredPosition += step;
            }
            var btn = clone.GetComponent<UnityEngine.UI.Button>();
            if (btn != null) btn.onClick.RemoveAllListeners();
            var mb = RuntimeUI.GetOrAdd<MissionMenuButton>(clone);
            mb.missionIndex = FreePlayIndex;
            mb.onPress = _ => StartFreePlay(false);
            foreach (var label in clone.GetComponentsInChildren<TMPro.TMP_Text>(true)) label.text = "Free Play";
            var snapper = clone.GetComponentInParent<LevelSnapScroller>(true);
            var cg = clone.GetComponent<CanvasGroup>();
            if (snapper != null && cg != null)
            {
                var list = new List<CanvasGroup>(snapper.levelItems ?? new CanvasGroup[0]);
                list.Remove(cg);
                int at = 0;
                for (int q = 0; q < list.Count; q++) if (list[q] != null && list[q].name == missionButtonPrefix + "0") { at = q + 1; break; }
                list.Insert(Mathf.Clamp(at, 0, list.Count), cg);
                snapper.levelItems = list.ToArray();
            }
        }

        // FIX: Exit > Yes pointed at a removed GameManager.QuitGame, No closed nothing useful
        void WireExitButton(UnityEngine.UI.Button b)
        {
            if (b.name == "Yes_Button")
            {
                var quitter = b.GetComponent<SimulatorHandFix>();
                if (quitter == null) quitter = b.gameObject.AddComponent<SimulatorHandFix>();
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(quitter.QuitGame);
            }
            else
            {
                var exit = FindExitMenuButton(b.transform);
                if (exit != null) b.onClick.AddListener(exit.CloseMenu);
            }
        }

        static PhysicalMenuButton FindExitMenuButton(Transform panelChild)
        {
            foreach (var p in FindObjectsByType<PhysicalMenuButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (p.subMenuPanel != null && panelChild.IsChildOf(p.subMenuPanel)) return p;
            return null;
        }

        void HideTestObjects()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                string n = root.name.ToLowerInvariant();
                if (n.StartsWith("egg") || n == "cube") root.SetActive(false);
            }
        }

        // ---------------- Flow ----------------
        public void StartMission(int index)
        {
            if (ending) return; // a mission is just finishing (shows the result first)
            var mission = MissionAt(index);
            if (mission == null || mission.locked || (!mission.freePlay && (mission.objectives == null || mission.objectives.Count == 0)))
            {
                Hud.Toast("Coming soon", mission != null ? $"{mission.missionName} is a placeholder.\nFill it in and untick 'locked'." : $"Mission {index} has no content yet.");
                return;
            }
            Begin(mission, index, false);
        }

        // Free play: every item and recipe, no timer or steps. keepItems = continue with what's on the table (e.g. the dish you just made)
        public void StartFreePlay(bool keepItems)
        {
            if (ending) return;
            if (freePlayMission == null) freePlayMission = freePlayOverride != null ? freePlayOverride : DefaultCookingContent.FreePlay();
            freePlayMission.freePlay = true;
            Begin(freePlayMission, FreePlayIndex, keepItems);
        }

        void Begin(MissionDefinition mission, int index, bool keepItems)
        {
            if (menuSensor != null) menuSensor.CloseMenuFromCode();
            resultOverlay.Hide();
            if (!keepItems) cooking.ClearAll(); // a new mission starts with an empty table
            if (KitchenAnchor.Instance != null) KitchenAnchor.Instance.OnMissionStart();

            current = mission;
            CurrentMissionIndex = index;
            cooking.SetContent(items, current.AllRecipes());
            cooking.SetDifficulty(current.difficulty);

            // Ids provided by the kitchen itself (e.g. the stove burner) are not spawnable
            var fixtureIds = new HashSet<string>();
            foreach (var f in FindObjectsByType<KitchenFixture>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(f.itemId)) fixtureIds.Add(f.itemId);

            var spawnable = new List<ItemDefinition>();
            // Cleaning tools are always available; pepper comes along whenever salt does (copy: never edit the mission asset)
            var spawnIds = new List<string>(current.spawnableItemIds);
            foreach (var extra in new[] { "sponge", "mop" }) if (!spawnIds.Contains(extra)) spawnIds.Add(extra);
            // Spatula for flipping / tossing / plating without pan tricks: whenever there's a pan or wok
            if ((spawnIds.Contains("pan") || spawnIds.Contains("wok")) && !spawnIds.Contains(SpatulaSystem.SpatulaId)) spawnIds.Add(SpatulaSystem.SpatulaId);
            if (spawnIds.Contains("salt") && !spawnIds.Contains("pepper")) spawnIds.Insert(spawnIds.IndexOf("salt") + 1, "pepper");
            foreach (var id in spawnIds)
            {
                if (fixtureIds.Contains(id)) continue;
                var d = items.FirstOrDefault(i => i != null && i.id == id);
                if (d != null) spawnable.Add(d);
                else Debug.LogWarning($"[CookingMR] Mission '{current.missionName}' lists unknown item id '{id}'.");
            }
            spawnMenu.SetItems(spawnable);
            spawnMenu.SetFreePlay(current.freePlay);
            spawnMenu.Close();

            int n = current.objectives.Count;
            progress = new int[n];
            completedAt = new float[n];
            objectiveIndex = 0;
            mistakes = 0;
            timePenalty = 0f;
            MessTracker.Reset();
            seasoning.ResetMission();
            steamSmoke.ResetMission();
            score = 0; accuracySum = 0f; accuracyCount = 0;
            log.Clear();
            startTime = Time.time;
            active = true; ending = false;

            Hud.Show(true);
            Hud.SetMission(current.missionName);
            Hud.SetMistakes(0, 0);
            Hud.SetObjectives(current.objectives, objectiveIndex);
            if (current.freePlay)
                Hud.Flash($"FREE PLAY: cook anything, no timer. {GameSettings.SpawnHandName} palm up (M key) for every item. Fill water at the sink tap (touch 'Keran', F key).", new Color(0.7f, 0.85f, 1f), 8f);
            else
                Hud.Flash($"Turn your {GameSettings.SpawnHandName} palm up for the Spawn Menu (M key). Drop items in the bin to throw them away. Wash dirty utensils under the sink tap.", new Color(0.7f, 0.85f, 1f), 6f);
            Log("Mission started");
            if (ghost != null) ghost.BeginMission(current, index); // record this run; replay the best one as a ghost
            ShowHintFor(0);
        }

        void ShowHintFor(int i)
        {
            if (current == null || current.difficulty == null || !current.difficulty.showHints) return;
            if (i < 0 || i >= current.objectives.Count || string.IsNullOrEmpty(current.objectives[i].hint)) return;
            Hud.Flash(current.objectives[i].hint, new Color(0.7f, 0.85f, 1f), 6f);
        }

        float Elapsed => Time.time - startTime;

        void Update()
        {
            // Editor/simulator shortcut: T = start Tutorial
            var kb = DebugShortcuts.Keyboard;
            if (!active && kb != null && kb.tKey.wasPressedThisFrame) StartMission(0);
            if (!active && kb != null && kb.yKey.wasPressedThisFrame) StartFreePlay(false); // Y = Free Play
            if (!InMission) return;
            float limit = current.TimeLimit;
            if (limit > 0)
            {
                float remaining = limit - Elapsed - timePenalty;
                Hud.SetTimer(remaining, limit);
                if (remaining <= 0) EndMission(false, "Time's up");
            }
            else Hud.SetTimer(Elapsed + timePenalty, 0);
        }

        public void ReportSpawn(string itemId) { Log("Spawned " + itemId); Evaluate(ObjectiveType.SpawnItem, itemId); }

        public void ReportAction(string action, string resultItemId)
        {
            Log($"{action} -> {resultItemId}");
            Hud.Flash($"{action}!  ->  {cooking.GetItem(resultItemId)?.displayName ?? resultItemId}", new Color(0.5f, 1f, 0.6f));
            CookingAudio.Play(Sfx.Ding, RuntimeUI.Head() != null ? RuntimeUI.Head().position : Vector3.zero, 0.8f);
            if (action == "Season") seasoning.Add(resultItemId != null && resultItemId.Contains("pepper") ? "pepper" : "salt", 2f);
            Evaluate(ObjectiveType.PerformAction, action);
            if (!string.IsNullOrEmpty(resultItemId)) Evaluate(ObjectiveType.CreateItem, resultItemId);
        }

        int score, accuracyCount;
        float accuracySum;
        public int Score => score;

        // Scored actions (chopping): points add up, accuracy % is averaged for the result screen
        public void ReportScore(string action, int points, float accuracyPercent, string detail)
        {
            if (!InMission) return;
            score += Mathf.Max(0, points);
            accuracySum += Mathf.Clamp(accuracyPercent, 0f, 100f); accuracyCount++;
            Log($"Score {action}: +{points} pts, {accuracyPercent:0}% ({detail})");
            Color c = accuracyPercent >= 85f ? new Color(0.45f, 1f, 0.55f) : accuracyPercent >= 60f ? new Color(1f, 0.85f, 0.4f) : new Color(1f, 0.55f, 0.4f);
            lastScoreMsg = $"{action}: {accuracyPercent:0}% accuracy  +{points} pts\n<size=80%>{detail}</size>";
            lastScoreColor = c;
            Hud.Flash(lastScoreMsg, c, 6f);
        }

        string lastScoreMsg; Color lastScoreColor;
        // Shows the last score again (the action's own "done" message replaces it otherwise)
        public void RepeatScoreFlash() { if (InMission && !string.IsNullOrEmpty(lastScoreMsg)) Hud.Flash(lastScoreMsg, lastScoreColor, 6f); }

        public int Mistakes => mistakes;
        public float TimePenalty => timePenalty;
        public float PenaltyPerMistake => current != null && current.difficulty != null ? Mathf.Max(0f, current.difficulty.mistakeTimePenalty) : 0f;
        float timePenalty;

        string MistakeTag => PenaltyPerMistake > 0 ? $" (-{PenaltyPerMistake:0}s)" : "";

        // Adds one mistake: costs time instead of a hard limit. Returns true if that ran the clock out (mission ends).
        bool CountMistake()
        {
            mistakes++;
            Hud.SetMistakes(mistakes, 0);
            var head = RuntimeUI.Head();
            Vector3 p = head != null ? head.position : Vector3.zero;
            CookingAudio.Play(Sfx.Mistake, p);
            float pen = PenaltyPerMistake;
            if (pen > 0)
            {
                timePenalty += pen;
                CookingAudio.Play(Sfx.TimePenalty, p, 0.7f);
                Log($"Time penalty -{pen:0}s");
                float limit = current.TimeLimit;
                if (limit > 0 && limit - Elapsed - timePenalty <= 0)
                {
                    Hud.Flash($"-{pen:0}s ... out of time!", new Color(1f, 0.4f, 0.4f), 5f);
                    EndMission(false, "Time's up", current.resultDelaySeconds);
                    return true;
                }
            }
            return false;
        }

        public void ReportMistake(string message)
        {
            if (!InMission) return;
            Log("Mistake: " + message);
            if (CountMistake()) return;
            Hud.Flash(message + MistakeTag, new Color(1f, 0.45f, 0.45f), 4f);
        }

        // The food was ruined (e.g. turned into sludge). Counted as a mistake; the mission goes on:
        // the player throws the ruined food in the bin, spawns fresh items and redoes the step.
        public void ReportRuined(string itemId, string itemName, string reason)
        {
            if (!InMission) return;
            Log($"Ruined: {reason} -> {itemId}");
            MessTracker.AddRuined();
            bool failItem = current.failItemIds != null && current.failItemIds.Contains(itemId);
            if (failItem && current.ruinedFoodFailsMission)
            {
                mistakes++;
                Hud.SetMistakes(mistakes, 0);
                Hud.Flash($"{reason}. The food turned into {itemName}!", new Color(1f, 0.4f, 0.4f), 5f);
                EndMission(false, $"Food turned into {itemName}", current.resultDelaySeconds);
                return;
            }
            if (CountMistake()) return;
            Hud.Flash($"{reason}. It turned into {itemName}{MistakeTag}. Bin it, spawn fresh items and redo the step.", new Color(1f, 0.45f, 0.45f), 6f);
        }

        void Evaluate(ObjectiveType type, string target)
        {
            if (!InMission) return;
            var objs = current.objectives;
            for (int i = 0; i < objs.Count; i++)
                if (objs[i].type == type && objs[i].target == target) progress[i]++;

            // Objectives complete in order; things done early still count when their turn comes.
            while (objectiveIndex < objs.Count && progress[objectiveIndex] >= Mathf.Max(1, objs[objectiveIndex].count))
            {
                completedAt[objectiveIndex] = Elapsed;
                Log("Step done: " + objs[objectiveIndex].instruction);
                objectiveIndex++;
                ShowHintFor(objectiveIndex);
            }
            Hud.SetObjectives(objs, objectiveIndex);
            if (!current.freePlay && objectiveIndex >= objs.Count) EndMission(true, "All steps complete", 1f);
        }

        public void GiveUp()
        {
            if (!InMission) return;
            if (current.freePlay) { EndFreePlay(); return; }
            EndMission(false, "Gave up");
        }

        // Leaves free play. Everything you made stays on the table (it's cleared when the next mission starts)
        public void EndFreePlay()
        {
            if (!IsFreePlay) return;
            active = false; ending = false;
            if (ghost != null) ghost.StopAll();
            spawnMenu.Close();
            Hud.Show(false);
            Hud.Toast("Free play ended", "Your food stays on the table. Pick a mission or Free Play from the menu.", 4f);
        }

        // Free play only: throw everything on the table away
        public void ClearTable() { if (IsFreePlay) cooking.ClearAll(); }

        // delay: seconds to look at the outcome (finished dish or sludge) before the result screen
        void EndMission(bool success, string reason, float delay = 0f)
        {
            if (!InMission) return;
            ending = true;
            endTime = Elapsed;
            if (delay > 0f) StartCoroutine(EndAfter(success, reason, delay));
            else FinishMission(success, reason);
        }

        float endTime;
        Texture2D lastPhoto;

        System.Collections.IEnumerator EndAfter(bool success, string reason, float delay)
        {
            yield return new WaitForSeconds(delay);
            FinishMission(success, reason);
        }

        void FinishMission(bool success, string reason)
        {
            if (!active) return;
            active = false; ending = false;
            Log("Mission ended: " + reason);

            var r = new MissionResult
            {
                missionName = current.missionName,
                missionIndex = CurrentMissionIndex,
                success = success,
                reason = reason,
                timeTaken = endTime,
                timeLimit = current.TimeLimit,
                mistakes = mistakes,
                dateTime = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                log = new List<string>(log),
            };
            for (int i = 0; i < current.objectives.Count; i++)
                r.steps.Add(new StepResult { instruction = current.objectives[i].instruction, completed = i < objectiveIndex, completedAt = i < objectiveIndex ? completedAt[i] : 0 });
            r.stars = !success ? 0 : (mistakes == 0 ? 3 : mistakes <= 2 ? 2 : 1);
            r.accuracy = accuracyCount > 0 ? accuracySum / accuracyCount : -1f;
            if (success && r.accuracy >= 0f && r.accuracy < 60f && r.stars > 1) r.stars--; // sloppy cuts cost a star

            // Mess penalty: spills on the table/floor, splashes, dropped/ruined/binned food, mistakes, puddles left
            r.cookingScore = score;
            r.leftoverPuddles = FluidBody.CountSpilledPuddles();
            r.messPenalty = Mathf.RoundToInt(MessTracker.Penalty(mistakes, r.leftoverPuddles, out r.messBreakdown));
            r.cleanliness = Mathf.Clamp(100f - r.messPenalty, 0f, 100f);
            r.spilledTableMl = MessTracker.TableMl; r.spilledFloorMl = MessTracker.FloorMl;
            r.splashes = MessTracker.Splashes; r.droppedFood = MessTracker.DroppedFood; r.ruinedFood = MessTracker.Ruined; r.wastedItems = MessTracker.Wasted;
            r.oilSpatters = MessTracker.Spatters; r.cleanedMl = MessTracker.CleanedMl;

            // Taste test (seasoning added over the mission) and plated-dish grading (+ photo)
            seasoning.Taste(current, out bool tasteApplies, out r.tasteLabel, out r.tasteScore, out r.saltDoses);
            Hud.Show(false); // keep the HUD out of the dish photo
            var dish = DishGrader.Grade(current, success);
            if (dish.found)
            {
                r.dishName = dish.dishName; r.donenessScore = dish.doneness; r.arrangementScore = dish.arrangement;
                r.hotnessScore = dish.hotness; r.platingScore = dish.total; r.servedTempC = dish.servedTempC;
            }
            lastPhoto = dish.photo;
            r.cookingScore = score + (dish.found ? dish.total : 0) + (tasteApplies ? r.tasteScore : 0);
            r.score = Mathf.Max(0, r.cookingScore - r.messPenalty);
            if (success && dish.found && dish.total < 40 && r.stars > 1) r.stars--;          // badly plated / cold / raw dish
            if (success && tasteApplies && r.tasteLabel != "Good" && r.stars > 1) r.stars--; // bland or too salty
            r.playerName = LeaderboardStore.PlayerName;
            Log($"Dish: {r.dishName} plating {r.platingScore} (cooked {r.donenessScore}, arranged {r.arrangementScore}, hot {r.hotnessScore}); taste {r.tasteLabel} ({r.saltDoses:0.0} salt)");
            if (success && r.cleanliness < 50f && r.stars > 1) r.stars--;  // a very messy kitchen costs a star
            if (success && r.cleanliness < 20f && r.stars > 1) r.stars--;  // a disaster zone costs another
            Log($"Mess: -{r.messPenalty} pts, cleanliness {r.cleanliness:0}% ({r.messBreakdown})");

            if (ghost != null && ghost.EndMission(r)) Log("New best run: saved as the ghost for this mission");
            var previousBest = ResultStore.BestFor(CurrentMissionIndex);
            ResultStore.Save(r);
            var entry = LeaderboardStore.Add(r, lastPhoto); // success AND failed runs go to the leaderboard
            if (!string.IsNullOrEmpty(LeaderboardStore.UploadUrl)) StartCoroutine(LeaderboardStore.Upload(entry));

            spawnMenu.Close();
            // The finished dish (and everything else) stays on the table. It's only cleared when a new mission starts.
            Hud.Show(false);
            int idx = CurrentMissionIndex;
            resultOverlay.Show(r, previousBest, () => StartMission(idx), null, () => StartFreePlay(true), lastPhoto);
        }

        void Log(string s) { log.Add($"[{RuntimeUI.FormatTime(active ? Elapsed : 0)}] {s}"); }
    }
}
