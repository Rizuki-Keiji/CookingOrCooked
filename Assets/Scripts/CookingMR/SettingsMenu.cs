using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CookingMR
{
    // Replaces the menu's Option sub-menu with a Settings panel: chef name (for the leaderboard and ghost replay),
    // left-handed mode, seated play, text size, steam & fog, ghost replay and Reset kitchen.
    // Opens with the menu's Option button (or the O key in the editor).
    public class SettingsMenu : MonoBehaviour
    {
        public static SettingsMenu Instance { get; private set; }
        public Key toggleKey = Key.O;
        [Tooltip("Seated play: counter top this far below your eyes (standing uses the Kitchen Anchor's value)")]
        public float seatedCounterBelowEyes = 0.38f;
        public int maxNameLength = 16;

        PhysicalMenuButton optionButton;
        GameObject panel, keyboard;
        bool manualOpen, editing, seatInit;
        float standingBelowEyes = -1f, resetArmedUntil;
        string editName = "";
        TextMeshPro nameText, infoText;
        TMP_Text lblLeft, lblSeat, lblText, lblFog, lblGhost, lblReset, lblEdit;

        void Awake() { Instance = this; }

        void Start()
        {
            foreach (var p in FindObjectsByType<PhysicalMenuButton>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                bool isOption = p.name.Contains("Option") || (p.transform.parent != null && p.transform.parent.name.Contains("Option"));
                if (!isOption) continue;
                optionButton = p;
                // The old Option sub-menu is replaced by this panel
                if (p.subMenuPanel != null) { p.subMenuPanel.gameObject.SetActive(false); p.subMenuPanel = null; }
                break;
            }
            if (optionButton == null) Debug.Log("[CookingMR] No Option button found: open Settings with the O key.");
            GameSettings.Changed += OnSettingsChanged;
            GameSettings.ApplyUI();
        }

        void OnDestroy() { GameSettings.Changed -= OnSettingsChanged; if (panel != null) Destroy(panel); }

        void OnSettingsChanged() { ApplySeated(true); GameSettings.ApplyUI(); Refresh(); }

        void ApplySeated(bool replace)
        {
            var k = KitchenAnchor.Instance;
            if (k == null) return;
            if (standingBelowEyes < 0f) standingBelowEyes = k.counterBelowEyes;
            float target = GameSettings.Seated ? seatedCounterBelowEyes : standingBelowEyes;
            if (Mathf.Approximately(k.counterBelowEyes, target)) return;
            k.counterBelowEyes = target;
            if (replace && k.IsShown) k.PlaceInFront();
        }

        void Update()
        {
            if (!seatInit && KitchenAnchor.Instance != null) { seatInit = true; ApplySeated(false); }
            var kb = DebugShortcuts.Keyboard;
            if (kb != null && kb[toggleKey].wasPressedThisFrame) manualOpen = !manualOpen;
            bool want = manualOpen || (optionButton != null && optionButton.isToggled && optionButton.gameObject.activeInHierarchy);
            if (want && panel == null) Open();
            else if (!want && panel != null) Close();
            if (panel != null && resetArmedUntil > 0f && Time.time > resetArmedUntil) { resetArmedUntil = 0f; Refresh(); }
        }

        // ---------- Panel ----------
        TMP_Text LabelOf(TouchButton3D b) => b != null ? b.GetComponentInChildren<TMP_Text>(true) : null;

        void Open()
        {
            var head = RuntimeUI.Head();
            Vector3 hp = head != null ? head.position : new Vector3(0, 1.5f, 0);
            Vector3 fwd = head != null ? head.forward : Vector3.forward; fwd.y = 0; if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward; fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = hp + fwd * 0.5f + right * 0.2f - Vector3.up * 0.08f;

            panel = new GameObject("SettingsPanel");
            panel.transform.position = pos;
            panel.transform.rotation = RuntimeUI.FaceViewerFlat(pos, hp);
            GameSettings.RegisterUI(panel.transform);

            float w = 0.31f, h = 0.33f, bw = 0.14f, bh = 0.034f, cx = 0.074f;
            RuntimeUI.Quad(panel.transform, "BG", new Vector3(0, 0, 0.003f), new Vector2(w, h), RuntimeUI.PanelColor, 20);
            RuntimeUI.Quad(panel.transform, "Header", new Vector3(0, h / 2f - 0.02f, 0.002f), new Vector2(w, 0.04f), new Color(0.95f, 0.55f, 0.15f, 0.95f), 21);
            var title = RuntimeUI.Text(panel.transform, "Title", new Vector3(0, h / 2f - 0.02f, 0), new Vector2(w - 0.02f, 0.04f), 11f, TextAlignmentOptions.Center, 23);
            title.text = "<b>Settings</b>";

            float y = h / 2f - 0.065f;
            nameText = RuntimeUI.Text(panel.transform, "Name", new Vector3(-0.04f, y, 0), new Vector2(0.21f, 0.03f), 7.5f, TextAlignmentOptions.Left, 23);
            lblEdit = LabelOf(RuntimeUI.Button(panel.transform, "Edit name", new Vector3(0.105f, y, 0), new Vector2(0.08f, 0.03f), RuntimeUI.ButtonColor, ToggleEdit, 7f, 22));

            y -= 0.048f;
            lblLeft = LabelOf(RuntimeUI.Button(panel.transform, "Left", new Vector3(-cx, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, () => GameSettings.LeftHanded = !GameSettings.LeftHanded, 7f, 22));
            lblSeat = LabelOf(RuntimeUI.Button(panel.transform, "Seat", new Vector3(cx, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, () => GameSettings.Seated = !GameSettings.Seated, 7f, 22));
            y -= 0.044f;
            lblText = LabelOf(RuntimeUI.Button(panel.transform, "Text", new Vector3(-cx, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, () => GameSettings.TextSize = (GameSettings.TextSize + 1) % GameSettings.TextSizeNames.Length, 7f, 22));
            lblFog = LabelOf(RuntimeUI.Button(panel.transform, "Fog", new Vector3(cx, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, () => GameSettings.SteamFog = !GameSettings.SteamFog, 7f, 22));
            y -= 0.044f;
            lblGhost = LabelOf(RuntimeUI.Button(panel.transform, "Ghost", new Vector3(-cx, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, () => GameSettings.Ghost = !GameSettings.Ghost, 7f, 22));
            lblReset = LabelOf(RuntimeUI.Button(panel.transform, "Reset", new Vector3(cx, y, 0), new Vector2(bw, bh), RuntimeUI.DangerColor, ResetKitchen, 7f, 22));
            y -= 0.042f;
            infoText = RuntimeUI.Text(panel.transform, "Info", new Vector3(0, y, 0), new Vector2(w - 0.02f, 0.03f), 5.5f, TextAlignmentOptions.Center, 23);
            infoText.color = new Color(0.8f, 0.85f, 0.9f);
            RuntimeUI.Button(panel.transform, "Close", new Vector3(0, -h / 2f + 0.025f, 0), new Vector2(0.12f, 0.03f), RuntimeUI.ButtonColor, CloseFromButton, 7.5f, 22);
            Refresh();
        }

        void Refresh()
        {
            if (panel == null) return;
            string On(bool b) => b ? "<color=#7CFF8A>On</color>" : "<color=#FF8A7C>Off</color>";
            if (nameText != null) nameText.text = editing ? $"Chef name: <b>{editName}</b><color=#FFC04A>_</color>" : $"Chef name: <b>{LeaderboardStore.PlayerName}</b>";
            if (lblEdit != null) lblEdit.text = editing ? "Done" : "Edit name";
            if (lblLeft != null) lblLeft.text = $"Left-handed: {On(GameSettings.LeftHanded)}";
            if (lblSeat != null) lblSeat.text = $"Seated play: {On(GameSettings.Seated)}";
            if (lblText != null) lblText.text = $"Text size: <b>{GameSettings.TextSizeNames[GameSettings.TextSize]}</b>";
            if (lblFog != null) lblFog.text = $"Steam & fog: {On(GameSettings.SteamFog)}";
            if (lblGhost != null) lblGhost.text = $"Ghost replay: {On(GameSettings.Ghost)}";
            if (lblReset != null) lblReset.text = resetArmedUntil > 0f ? "Tap again to reset" : "Reset kitchen";
            if (infoText != null)
            {
                var mm = MissionManager.Instance;
                string reset = mm != null && mm.InMission && !mm.IsFreePlay ? "Reset restarts the current mission." : "Reset clears the table and puddles.";
                infoText.text = $"Spawn Menu: turn your {GameSettings.SpawnHandName} palm up.  {reset}";
            }
        }

        void Close()
        {
            if (editing) CommitName();
            if (panel != null) Destroy(panel);
            panel = null; keyboard = null; nameText = infoText = null;
            lblLeft = lblSeat = lblText = lblFog = lblGhost = lblReset = lblEdit = null;
            resetArmedUntil = 0f;
        }

        void CloseFromButton()
        {
            manualOpen = false;
            if (optionButton != null && optionButton.isToggled) optionButton.CloseMenu();
            Close();
        }

        // ---------- Name keyboard ----------
        void ToggleEdit()
        {
            if (editing) { CommitName(); return; }
            editing = true;
            editName = LeaderboardStore.PlayerName;
            if (keyboard == null) BuildKeyboard();
            keyboard.SetActive(true);
            Refresh();
        }

        void CommitName()
        {
            string n = editName.Trim();
            if (n.Length > 0) LeaderboardStore.PlayerName = n;
            editing = false;
            if (keyboard != null) keyboard.SetActive(false);
            Refresh();
        }

        void BuildKeyboard()
        {
            string[] rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL-", "ZXCVBNM_.'" };
            float key = 0.025f, gap = 0.028f, kw = gap * 10 + 0.01f, kh = gap * 5 + 0.012f;
            keyboard = new GameObject("NameKeyboard");
            keyboard.transform.SetParent(panel.transform, false);
            keyboard.transform.localPosition = new Vector3(0, -0.165f - kh / 2f - 0.01f, 0);
            RuntimeUI.Quad(keyboard.transform, "BG", new Vector3(0, 0, 0.003f), new Vector2(kw, kh), RuntimeUI.PanelColor, 20);
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    char ch = rows[r][c];
                    Vector3 p = new Vector3((c - 4.5f) * gap, kh / 2f - 0.02f - r * gap, 0);
                    RuntimeUI.Button(keyboard.transform, ch.ToString(), p, new Vector2(key, key), RuntimeUI.NeutralColor, () => Type(ch), 8f, 22);
                }
            float by = kh / 2f - 0.02f - 4 * gap;
            RuntimeUI.Button(keyboard.transform, "Space", new Vector3(-0.085f, by, 0), new Vector2(0.09f, key), RuntimeUI.NeutralColor, () => Type(' '), 7f, 22);
            RuntimeUI.Button(keyboard.transform, "Delete", new Vector3(0.01f, by, 0), new Vector2(0.08f, key), RuntimeUI.DangerColor, Backspace, 7f, 22);
            RuntimeUI.Button(keyboard.transform, "Done", new Vector3(0.1f, by, 0), new Vector2(0.075f, key), RuntimeUI.GoodColor, CommitName, 7f, 22);
        }

        void Type(char c)
        {
            if (!editing || editName.Length >= maxNameLength) return;
            if (char.IsLetter(c)) c = editName.Length == 0 || editName.EndsWith(" ") ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
            if (c == ' ' && (editName.Length == 0 || editName.EndsWith(" "))) return;
            editName += c;
            Refresh();
        }

        void Backspace()
        {
            if (!editing || editName.Length == 0) return;
            editName = editName.Substring(0, editName.Length - 1);
            Refresh();
        }

        // ---------- Reset kitchen ----------
        void ResetKitchen()
        {
            if (resetArmedUntil <= 0f || Time.time > resetArmedUntil) { resetArmedUntil = Time.time + 3f; Refresh(); return; }
            resetArmedUntil = 0f;
            foreach (var b in StoveBurner.All.ToArray()) if (b != null) b.TurnOff();
            if (KitchenSink.Instance != null) KitchenSink.Instance.SetOn(false);
            var k = KitchenAnchor.Instance;
            FluidBody.WipeSpilledNear(k != null ? k.transform.position : Vector3.zero, 5f, 1f);
            var mm = MissionManager.Instance;
            if (mm != null && mm.InMission && !mm.IsFreePlay) mm.RestartCurrent();
            else if (CookingManager.Instance != null) CookingManager.Instance.ClearAll();
            if (k != null && k.IsShown) k.PlaceInFront();
            CloseFromButton();
        }
    }
}
