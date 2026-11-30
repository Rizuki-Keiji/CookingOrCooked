using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Top-left, head-locked (lazy follow) quest overlay: mission name, timer, objectives, feedback line.
    public class QuestHUD : MonoBehaviour
    {
        [Tooltip("Offset from the head: x = left/right, y = up/down, z = distance")]
        public Vector3 viewOffset = new Vector3(-0.19f, 0.09f, 0.6f);
        public float followSpeed = 7f;
        public Vector2 panelSize = new Vector2(0.23f, 0.16f);

        GameObject root;
        TextMeshPro title, timer, body, flash;
        float flashUntil;
        bool toastOnly;
        float toastUntil;
        int mistakeCount, mistakeMax;
        List<ObjectiveDefinition> lastObjectives;
        GameObject meterRoot, meterFill; TextMeshPro meterLabel, burnerText; Renderer meterRend; MaterialPropertyBlock meterMpb;
        float nextMeter, meterW;
        readonly Dictionary<StoveBurner, float> litSince = new Dictionary<StoveBurner, float>();
        readonly Dictionary<CookingItem, float> onBurnerSince = new Dictionary<CookingItem, float>();
        int lastCurrent;

        // Card colours
        static readonly Color CardBody = new Color(0.11f, 0.12f, 0.15f, 0.78f);
        static readonly Color CardHeader = new Color(1f, 0.62f, 0.22f, 0.96f);
        static readonly Color NowBox = new Color(1f, 0.62f, 0.22f, 0.18f);
        static readonly Color Divider = new Color(1f, 1f, 1f, 0.12f);
        GameObject nowBox; TextMeshPro nowText, stepsText, burnerText2;
        const int MaxListedSteps = 6;

        void Awake() { Build(); root.SetActive(false); }

        // Recipe / mission card:
        //  [ orange header: mission name ............ timer ]
        //  [ NOW: current step (highlighted box)            ]
        //  [ numbered step list (window around the current) ]
        //  [ flash / warning line                           ]
        //  -------------------------------------------------
        //  [ MESS METER bar + burner timers (2 columns)      ]
        void Build()
        {
            root = new GameObject("QuestHUD");
            GameSettings.RegisterUI(root.transform);
            float w = panelSize.x, h = panelSize.y;
            float top = h / 2f;
            RuntimeUI.Quad(root.transform, "BG", new Vector3(0, 0, 0.004f), panelSize, CardBody, 20);
            RuntimeUI.Quad(root.transform, "Header", new Vector3(0, top - 0.014f, 0.003f), new Vector2(w, 0.028f), CardHeader, 21);
            title = RuntimeUI.Text(root.transform, "Title", new Vector3(-0.025f, top - 0.014f, 0), new Vector2(w - 0.07f, 0.024f), 8.5f, TextAlignmentOptions.Left, 24);
            title.color = new Color(0.12f, 0.08f, 0.04f);
            Fit(title, 5f, 8.5f, TextOverflowModes.Ellipsis);
            timer = RuntimeUI.Text(root.transform, "Timer", new Vector3(w / 2f - 0.03f, top - 0.014f, 0), new Vector2(0.05f, 0.024f), 9f, TextAlignmentOptions.Right, 24);

            nowBox = RuntimeUI.Quad(root.transform, "NowBox", new Vector3(0, top - 0.05f, 0.003f), new Vector2(w - 0.014f, 0.036f), NowBox, 21);
            nowText = RuntimeUI.Text(root.transform, "Now", new Vector3(0, top - 0.05f, 0), new Vector2(w - 0.026f, 0.032f), 7f, TextAlignmentOptions.Left, 24);
            Fit(nowText, 4.5f, 7f, TextOverflowModes.Ellipsis);

            float listTop = top - 0.072f, listH = h - 0.072f - 0.026f;
            stepsText = RuntimeUI.Text(root.transform, "Steps", new Vector3(0, listTop - listH / 2f, 0), new Vector2(w - 0.026f, listH), 6f, TextAlignmentOptions.TopLeft, 24);
            Fit(stepsText, 4f, 6f, TextOverflowModes.Ellipsis);
            body = stepsText; // toast messages use the same area

            flash = RuntimeUI.Text(root.transform, "Flash", new Vector3(0, -top + 0.012f, 0), new Vector2(w - 0.026f, 0.02f), 6f, TextAlignmentOptions.Left, 24);
            Fit(flash, 4f, 6f, TextOverflowModes.Ellipsis);

            // Live mess meter + burner timers, attached under the card
            meterRoot = new GameObject("MessMeter");
            meterRoot.transform.SetParent(root.transform, false);
            meterRoot.transform.localPosition = new Vector3(0, -top, 0);
            float mh = 0.058f; meterW = w - 0.026f;
            RuntimeUI.Quad(meterRoot.transform, "BG", new Vector3(0, -mh / 2f, 0.004f), new Vector2(w, mh), CardBody, 20);
            RuntimeUI.Quad(meterRoot.transform, "Divider", new Vector3(0, -0.001f, 0.003f), new Vector2(w - 0.014f, 0.0015f), Divider, 21);
            meterLabel = RuntimeUI.Text(meterRoot.transform, "Label", new Vector3(0, -0.009f, 0), new Vector2(meterW, 0.011f), 5.5f, TextAlignmentOptions.Left, 24);
            Fit(meterLabel, 4f, 5.5f, TextOverflowModes.Ellipsis);
            RuntimeUI.Quad(meterRoot.transform, "Track", new Vector3(0, -0.02f, 0.003f), new Vector2(meterW, 0.007f), new Color(1f, 1f, 1f, 0.12f), 21);
            meterFill = RuntimeUI.Quad(meterRoot.transform, "Fill", new Vector3(0, -0.02f, 0.002f), new Vector2(meterW, 0.007f), new Color(0.45f, 0.9f, 0.5f, 1f), 22);
            meterRend = meterFill.GetComponentInChildren<Renderer>(); meterMpb = new MaterialPropertyBlock();
            burnerText = RuntimeUI.Text(meterRoot.transform, "BurnersL", new Vector3(-meterW / 4f, -0.04f, 0), new Vector2(meterW / 2f, 0.028f), 5f, TextAlignmentOptions.TopLeft, 24);
            burnerText2 = RuntimeUI.Text(meterRoot.transform, "BurnersR", new Vector3(meterW / 4f, -0.04f, 0), new Vector2(meterW / 2f, 0.028f), 5f, TextAlignmentOptions.TopLeft, 24);
            Fit(burnerText, 3.5f, 5f, TextOverflowModes.Ellipsis); Fit(burnerText2, 3.5f, 5f, TextOverflowModes.Ellipsis);
        }

        static void Fit(TextMeshPro t, float min, float max, TextOverflowModes overflow)
        {
            t.enableAutoSizing = true; t.fontSizeMin = min; t.fontSizeMax = max;
            t.overflowMode = overflow;
        }

        void UpdateMeter()
        {
            var mm = MissionManager.Instance;
            bool show = !toastOnly && mm != null && mm.InMission;
            if (meterRoot.activeSelf != show) meterRoot.SetActive(show);
            if (!show || Time.time < nextMeter) return;
            nextMeter = Time.time + 0.25f;

            if (mm.IsFreePlay) { meterLabel.text = "<color=#9A9A9A>Mess meter: off in Free Play</color>"; SetFill(1f, new Color(0.5f, 0.5f, 0.55f)); }
            else
            {
                float clean = MessTracker.LiveCleanliness(mm.Mistakes, FluidBody.CountSpilledPuddles());
                Color c = clean >= 80f ? new Color(0.45f, 0.9f, 0.5f) : clean >= 50f ? new Color(1f, 0.82f, 0.4f) : new Color(1f, 0.42f, 0.4f);
                string word = clean >= 90f ? "Spotless" : clean >= 70f ? "Tidy" : clean >= 50f ? "Messy" : clean >= 25f ? "Very messy" : "Disaster!";
                meterLabel.text = $"<b>MESS METER</b>  {word}  <b>{clean:0}%</b> clean  <color=#BBBBBB>mop / sponge = points back</color>";
                SetFill(clean / 100f, c);
            }
            var lines = BurnerTimers().TrimEnd('\n').Split('\n');
            var left = new StringBuilder(); var right = new StringBuilder();
            for (int i = 0; i < lines.Length; i++) (i % 2 == 0 ? left : right).Append(lines[i]).Append('\n');
            burnerText.text = left.ToString(); burnerText2.text = right.ToString();
        }

        void SetFill(float f, Color c)
        {
            f = Mathf.Clamp(f, 0.001f, 1f);
            // Keep the bar's real size (meterW x 7 mm) and only shrink its width.
            // Previously this set the scale to (f, 1, 1), which turned the 7 mm bar into a ~1 m tall grey sheet.
            meterFill.transform.localScale = new Vector3(meterW * f, 0.007f, 1f);
            meterFill.transform.localPosition = new Vector3(-meterW * 0.5f * (1f - f), -0.02f, 0.002f);
            FxUtil.Tint(meterRend, c, meterMpb);
        }

        // One line per burner: lit/level, how long it has been on, what is cooking on it and for how long
        string BurnerTimers()
        {
            var list = new List<StoveBurner>(StoveBurner.All);
            if (list.Count == 0) return "";
            var ka = KitchenAnchor.Instance;
            list.Sort((a, b) => ka != null ? ka.transform.InverseTransformPoint(a.transform.position).x.CompareTo(ka.transform.InverseTransformPoint(b.transform.position).x) : 0);
            var cm = CookingManager.Instance;
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                var bu = list[i];
                if (bu.IsLit) { if (!litSince.ContainsKey(bu)) litSince[bu] = Time.time; } else litSince.Remove(bu);
                sb.Append(bu.IsLit ? "<color=#FF9A4A>" : "<color=#7A7A7A>").Append("<b>").Append(string.IsNullOrEmpty(bu.PositionTag) ? "B" + (i + 1) : bu.PositionTag).Append("</b> ");
                sb.Append(bu.IsLit ? bu.level.ToString().ToUpper() + " " + RuntimeUI.FormatTime(Time.time - litSince[bu]) : "off").Append("</color>");
                if (cm != null)
                    foreach (var it in cm.LiveItems)
                    {
                        if (it == null || it.IsFixture || StoveBurner.Under(it.transform.position) != bu) { if (it != null && onBurnerSince.ContainsKey(it) && !AnyUnder(list, it)) onBurnerSince.Remove(it); continue; }
                        if (!onBurnerSince.ContainsKey(it)) onBurnerSince[it] = Time.time;
                        if (!bu.IsLit) continue;
                        sb.Append(" - ").Append(it.DisplayName).Append(" <b>").Append(RuntimeUI.FormatTime(Time.time - onBurnerSince[it])).Append("</b>");
                        break;
                    }
                sb.Append("\n");
            }
            return sb.ToString();
        }

        static bool AnyUnder(List<StoveBurner> list, CookingItem it) { foreach (var b in list) if (b.IsUnder(it.transform.position, 0.03f)) return true; return false; }

        public void Show(bool show)
        {
            toastOnly = false;
            root.SetActive(show);
            if (show) SnapToHead();
        }

        public void SetMission(string missionName) { title.text = $"<b>{missionName}</b>"; flash.text = ""; nowText.text = ""; stepsText.text = ""; }

        public void SetTimer(float remaining, float limit)
        {
            if (limit <= 0) { timer.text = RuntimeUI.FormatTime(remaining); timer.color = new Color(0.12f, 0.08f, 0.04f); return; }
            timer.text = RuntimeUI.FormatTime(remaining);
            timer.color = remaining < 30f ? new Color(0.7f, 0.05f, 0.05f) : new Color(0.12f, 0.08f, 0.04f);
        }

        // max = 0 means unlimited (the count is only shown once a mistake was made)
        public void SetMistakes(int count, int max)
        {
            mistakeCount = count; mistakeMax = max;
            if (lastObjectives != null && !toastOnly) SetObjectives(lastObjectives, lastCurrent);
        }

        public void SetObjectives(List<ObjectiveDefinition> objectives, int current)
        {
            lastObjectives = objectives; lastCurrent = current;
            nowBox.SetActive(true); nowText.gameObject.SetActive(true);
            var now = new StringBuilder();
            if (current < objectives.Count) now.Append("<color=#FFB547><b>NOW ").Append(current + 1).Append("/").Append(objectives.Count).Append(":</b></color> ").Append(objectives[current].instruction);
            else now.Append("<color=#7CDB8A><b>All steps done!</b></color>");
            if (mistakeMax > 0 || mistakeCount > 0)
            {
                string col = mistakeMax > 0 && mistakeCount >= mistakeMax - 1 && mistakeCount > 0 ? "#FF7A7A" : mistakeCount > 0 ? "#FFB547" : "#9A9A9A";
                now.Append("   <color=").Append(col).Append("><size=85%>Mistakes ").Append(mistakeCount);
                if (mistakeMax > 0) now.Append("/").Append(mistakeMax);
                now.Append("</size></color>");
            }
            nowText.text = now.ToString();

            // Show a window of steps around the current one so long recipes never overflow the card
            int first = Mathf.Clamp(current - 2, 0, Mathf.Max(0, objectives.Count - MaxListedSteps));
            int last = Mathf.Min(objectives.Count, first + MaxListedSteps);
            var sb = new StringBuilder();
            if (first > 0) sb.Append("<color=#7CDB8A>... ").Append(first).Append(" done</color>\n");
            for (int i = first; i < last; i++)
            {
                string t = objectives[i].instruction;
                if (t.Length > 60) t = t.Substring(0, 58) + "...";
                if (i < current) sb.Append("<color=#7CDB8A><s>").Append(i + 1).Append(". ").Append(t).Append("</s></color>\n");
                else if (i == current) sb.Append("<color=#FFFFFF><b>> ").Append(i + 1).Append(". ").Append(t).Append("</b></color>\n");
                else sb.Append("<color=#A8A8A8>").Append(i + 1).Append(". ").Append(t).Append("</color>\n");
            }
            if (last < objectives.Count) sb.Append("<color=#888888>+ ").Append(objectives.Count - last).Append(" more</color>");
            stepsText.text = sb.ToString();
        }

        public void Flash(string msg, Color color, float seconds = 3f)
        {
            flash.text = msg;
            flash.color = color;
            flashUntil = Time.time + seconds;
        }

        // Short message even when no mission runs (e.g. "Coming soon")
        public void Toast(string titleText, string msg, float seconds = 3f)
        {
            title.text = $"<b>{titleText}</b>"; timer.text = ""; body.text = msg; flash.text = "";
            nowText.text = ""; nowBox.SetActive(false);
            lastObjectives = null;
            toastOnly = true; toastUntil = Time.time + seconds;
            root.SetActive(true); SnapToHead();
        }

        void SnapToHead()
        {
            var head = RuntimeUI.Head();
            if (head == null) return;
            root.transform.position = head.TransformPoint(viewOffset);
            root.transform.rotation = Quaternion.LookRotation(root.transform.position - head.position, head.up);
        }

        void LateUpdate()
        {
            if (!root.activeSelf) return;
            if (toastOnly && Time.time > toastUntil) { root.SetActive(false); toastOnly = false; return; }
            if (flash.text.Length > 0 && Time.time > flashUntil) flash.text = "";
            UpdateMeter();

            var head = RuntimeUI.Head();
            if (head == null) return;
            Vector3 targetPos = head.TransformPoint(viewOffset);
            Quaternion targetRot = Quaternion.LookRotation(targetPos - head.position, head.up);
            float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            root.transform.position = Vector3.Lerp(root.transform.position, targetPos, k);
            root.transform.rotation = Quaternion.Slerp(root.transform.rotation, targetRot, k);
        }

        void OnDestroy() { if (root != null) Destroy(root); }
    }
}
