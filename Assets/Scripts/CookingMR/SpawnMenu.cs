using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CookingMR
{
    // Spawn Menu: opened by turning the LEFT palm up (hold), or M on keyboard.
    // Touch an item button -> after 'spawnDelay' the item appears in front of the menu.
    public class SpawnMenu : MonoBehaviour
    {
        [Header("Palm-up gesture (left hand)")]
        public float palmUpHoldTime = 0.6f;
        [Range(0f, 1f)] public float palmUpDot = 0.75f;
        [Tooltip("Tick this if the menu opens when the BACK of your hand faces up")]
        public bool invertPalmNormal = false;
        public float toggleCooldown = 1.0f;

        [Header("Spawning")]
        public float spawnDelay = 1.0f;
        [Tooltip("After one item is requested, ignore further spawn presses for this many seconds (stops one hand poke from spawning several items). 0.1 - 0.25 works well.")]
        [Range(0f, 1f)] public float spawnCooldown = 0.25f;
        public int columns = 3;

        [Header("Keyboard (editor/simulator)")]
        public Key toggleKey = Key.M;

        public bool IsOpen => root != null && root.activeSelf;
        public IReadOnlyList<ItemDefinition> Items => items; // used by the Debug Panel

        GameObject root;
        Transform buttonsParent;
        readonly List<ItemDefinition> items = new List<ItemDefinition>();
        float palmTimer, cooldown;
        bool palmLatch;
        int nextSlot;
        float lastSpawnRequest = -10f;
        public float SpawnCooldownRemaining => Mathf.Max(0f, spawnCooldown - (Time.unscaledTime - lastSpawnRequest));

        void Awake()
        {
            root = new GameObject("SpawnMenu");
            GameSettings.RegisterUI(root.transform);
            root.SetActive(false);
        }

        [Tooltip("Items per page (free play has a lot of items)")]
        public int pageSize = 12;
        int page;
        bool freePlay;
        int PageCount => Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)Mathf.Max(1, pageSize)));
        int PageStart => page * Mathf.Max(1, pageSize);

        public void SetItems(List<ItemDefinition> defs)
        {
            items.Clear();
            items.AddRange(defs);
            page = 0;
            Rebuild();
        }

        // Free play: bottom row shows Clear Table + End Free Play instead of Give Up
        public void SetFreePlay(bool on) { if (freePlay == on) return; freePlay = on; Rebuild(); }

        void TurnPage(int delta) { page = (page + delta + PageCount) % PageCount; Rebuild(); }

        void Rebuild()
        {
            bool wasOpen = root.activeSelf;
            foreach (Transform c in root.transform) Destroy(c.gameObject);

            float bw = 0.095f, bh = 0.05f, gap = 0.01f;
            page = Mathf.Clamp(page, 0, PageCount - 1);
            int start = PageStart, count = Mathf.Min(Mathf.Max(1, pageSize), items.Count - start);
            int rowsN = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(0, count) / (float)columns));
            float w = columns * bw + (columns - 1) * gap + 0.03f;
            float h = 0.05f + rowsN * (bh + gap) + bh + 0.03f;
            float top = h / 2f;

            RuntimeUI.Quad(root.transform, "BG", new Vector3(0, 0, 0.004f), new Vector2(w, h), RuntimeUI.PanelColor, 0);
            var title = RuntimeUI.Text(root.transform, "Title", new Vector3(-0.03f, top - 0.022f, 0), new Vector2(w - 0.08f, 0.03f), 12, TextAlignmentOptions.Left, 5);
            title.text = PageCount > 1 ? $"<b>Spawn Item</b>  <size=75%>{page + 1}/{PageCount}</size>" : "<b>Spawn Item</b>";
            if (PageCount > 1)
            {
                RuntimeUI.Button(root.transform, "<", new Vector3(w / 2f - 0.115f, top - 0.022f, 0), new Vector2(0.035f, 0.03f), RuntimeUI.ButtonColor, () => TurnPage(-1), 12);
                RuntimeUI.Button(root.transform, ">", new Vector3(w / 2f - 0.073f, top - 0.022f, 0), new Vector2(0.035f, 0.03f), RuntimeUI.ButtonColor, () => TurnPage(1), 12);
            }
            RuntimeUI.Button(root.transform, "X", new Vector3(w / 2f - 0.03f, top - 0.022f, 0), new Vector2(0.035f, 0.03f), RuntimeUI.NeutralColor, Close, 12);

            for (int i = 0; i < count; i++)
            {
                var def = items[start + i];
                int r = i / columns, c = i % columns;
                float x = -w / 2f + 0.015f + bw / 2f + c * (bw + gap);
                float y = top - 0.05f - bh / 2f - r * (bh + gap);
                string label = def.displayName + (i < 9 ? $"\n<size=60%><color=#BBBBBB>[{i + 1}]</color></size>" : "");
                RuntimeUI.Button(root.transform, label, new Vector3(x, y, 0), new Vector2(bw, bh), RuntimeUI.ButtonColor, () => RequestSpawn(def), 11);
            }

            float by = -top + 0.015f + bh / 2f;
            if (freePlay)
            {
                RuntimeUI.Button(root.transform, "Clear Table", new Vector3(-0.075f, by, 0), new Vector2(0.13f, bh * 0.8f), RuntimeUI.NeutralColor,
                    () => { if (MissionManager.Instance != null) MissionManager.Instance.ClearTable(); }, 11);
                RuntimeUI.Button(root.transform, "End Free Play", new Vector3(0.075f, by, 0), new Vector2(0.13f, bh * 0.8f), RuntimeUI.DangerColor,
                    () => { if (MissionManager.Instance != null) MissionManager.Instance.GiveUp(); }, 11);
            }
            else
                RuntimeUI.Button(root.transform, "Give Up", new Vector3(0, by, 0), new Vector2(0.14f, bh * 0.8f), RuntimeUI.DangerColor,
                    () => { if (MissionManager.Instance != null) MissionManager.Instance.GiveUp(); }, 11);

            root.SetActive(wasOpen);
        }

        public void Open(Vector3 position)
        {
            var head = RuntimeUI.Head();
            root.transform.position = position;
            if (head != null) root.transform.rotation = RuntimeUI.FaceViewerFlat(position, head.position);
            root.SetActive(true);
            nextSlot = 0;
        }

        public void OpenInFront()
        {
            var head = RuntimeUI.Head();
            if (head == null) return;
            Vector3 fwd = head.forward; fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            Open(head.position + fwd * 0.45f + Vector3.down * 0.15f + Vector3.Cross(Vector3.up, fwd) * -0.12f);
        }

        public void Close() { if (root != null) root.SetActive(false); }

        void Update()
        {
            if (cooldown > 0) cooldown -= Time.deltaTime;
            var mm = MissionManager.Instance;
            if (mm == null || !mm.InMission) { if (IsOpen) Close(); return; }

            // Keyboard
            var kb = DebugShortcuts.Keyboard;
            if (kb != null)
            {
                if (kb[toggleKey].wasPressedThisFrame) { if (IsOpen) Close(); else OpenInFront(); }
                if (IsOpen)
                {
                    for (int i = 0; i < Mathf.Min(9, items.Count - PageStart); i++)
                        if (kb[(Key)((int)Key.Digit1 + i)].wasPressedThisFrame) RequestSpawn(items[PageStart + i]);
                    if (PageCount > 1 && kb.pageDownKey.wasPressedThisFrame) TurnPage(1);
                    if (PageCount > 1 && kb.pageUpKey.wasPressedThisFrame) TurnPage(-1);
                }
            }

            // Palm-up gesture on the LEFT hand
            var hti = HandTouchInput.Instance;
            if (hti != null && hti.TryGetPalm(GameSettings.SpawnPalmLeft, out Pose palm))
            {
                Vector3 palmFacing = palm.rotation * (invertPalmNormal ? Vector3.up : Vector3.down);
                bool palmUp = Vector3.Dot(palmFacing, Vector3.up) > palmUpDot;
                if (!palmUp) { palmTimer = 0; palmLatch = false; }
                else if (!palmLatch)
                {
                    palmTimer += Time.deltaTime;
                    if (palmTimer >= palmUpHoldTime && cooldown <= 0)
                    {
                        palmLatch = true; cooldown = toggleCooldown;
                        if (IsOpen) Close();
                        else Open(palm.position + Vector3.up * 0.15f);
                    }
                }
            }
        }

        public void RequestSpawn(ItemDefinition def)
        {
            if (!IsOpen || def == null) return;
            if (Time.unscaledTime - lastSpawnRequest < spawnCooldown) return; // cooldown: ignore repeated presses
            lastSpawnRequest = Time.unscaledTime;
            StartCoroutine(SpawnRoutine(def, NextSpawnPoint()));
        }

        Vector3 NextSpawnPoint()
        {
            var kitchen = KitchenAnchor.Instance;
            if (kitchen != null && kitchen.IsShown) return kitchen.FindFreeSpawnPoint();

            var t = root.transform;
            Vector3 toPlayer = -t.forward;
            Vector3 basePos = t.position + Vector3.down * 0.2f + toPlayer * 0.12f;
            Vector3 p = basePos;
            for (int tries = 0; tries < 5; tries++)
            {
                int slot = nextSlot % 5; nextSlot++;
                float offset = (slot - 2) * 0.13f; // -0.26 .. 0.26
                p = basePos + t.right * offset;
                bool free = true;
                if (CookingManager.Instance != null)
                    foreach (var it in CookingManager.Instance.LiveItems)
                        if (it != null && Vector3.Distance(it.transform.position, p) < 0.1f) { free = false; break; }
                if (free) break;
            }
            return p;
        }

        IEnumerator SpawnRoutine(ItemDefinition def, Vector3 pos)
        {
            var marker = new GameObject("Spawning_" + def.id);
            marker.transform.position = pos;
            var txt = RuntimeUI.Text(marker.transform, "T", Vector3.zero, new Vector2(0.2f, 0.03f), 10, TextAlignmentOptions.Center, 30);
            var ring = RuntimeUI.Quad(marker.transform, "Glow", new Vector3(0, 0, 0.003f), new Vector2(0.06f, 0.06f), new Color(1f, 0.7f, 0.2f, 0.35f), 29);

            float t = 0;
            while (t < spawnDelay)
            {
                t += Time.deltaTime;
                var head = RuntimeUI.Head();
                if (head != null) marker.transform.rotation = Quaternion.LookRotation(marker.transform.position - head.position);
                txt.text = $"{def.displayName}  {Mathf.Max(0, spawnDelay - t):0.0}s";
                ring.transform.localScale = Vector3.one * (0.03f + 0.05f * (t / Mathf.Max(0.01f, spawnDelay)));
                yield return null;
            }
            Destroy(marker);

            if (MissionManager.Instance == null || !MissionManager.Instance.InMission) yield break;
            CookingManager.Instance.SpawnItem(def, pos, Quaternion.identity);
            CookingAudio.Play(Sfx.Spawn, pos);
            MissionManager.Instance.ReportSpawn(def.id);
        }

        void OnDestroy() { if (root != null) Destroy(root); }
    }
}
