using System;
using System.Text;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // Result screen shown when a mission ends. Data comes from MissionResult (also saved via ResultStore).
    public class ResultOverlay : MonoBehaviour
    {
        GameObject root;
        public bool IsOpen => root != null;

        public void Show(MissionResult r, MissionResult best, Action onRetry, Action onClose, Action onFreePlay = null, Texture2D photo = null)
        {
            Hide();
            var head = RuntimeUI.Head();
            root = new GameObject("ResultOverlay");
            GameSettings.RegisterUI(root.transform);
            if (head != null)
            {
                Vector3 fwd = head.forward; fwd.y = 0; fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
                root.transform.position = head.position + fwd * 0.6f + Vector3.down * 0.08f;
                root.transform.rotation = RuntimeUI.FaceViewerFlat(root.transform.position, head.position);
            }

            float w = 0.36f, h = 0.44f;
            RuntimeUI.Quad(root.transform, "BG", new Vector3(0, 0, 0.004f), new Vector2(w, h), RuntimeUI.PanelColor, 40);
            var title = RuntimeUI.Text(root.transform, "Title", new Vector3(0, h / 2f - 0.025f, 0), new Vector2(w - 0.03f, 0.04f), 18, TextAlignmentOptions.Center, 41);
            title.text = r.success ? "<color=#7CDB8A><b>MISSION COMPLETE</b></color>" : "<color=#FF7A7A><b>MISSION FAILED</b></color>";

            var sb = new StringBuilder();
            sb.Append("<b>").Append(r.missionName).Append("</b>\n");
            if (!r.success && !string.IsNullOrEmpty(r.reason)) sb.Append("<color=#FFB547>").Append(r.reason).Append("</color>\n");
            sb.Append("Stars: <b>").Append(r.stars).Append("/3</b>    Time: <b>").Append(RuntimeUI.FormatTime(r.timeTaken)).Append("</b>");
            if (r.timeLimit > 0) sb.Append(" / ").Append(RuntimeUI.FormatTime(r.timeLimit));
            sb.Append("    Mistakes: <b>").Append(r.mistakes).Append("</b>\n");
            sb.Append("Score: <b>").Append(r.score).Append(" pts</b>");
            if (r.accuracy >= 0f) sb.Append("    Cut accuracy: <b>").Append(r.accuracy.ToString("0")).Append("%</b>");
            sb.Append("\n");
            if (!string.IsNullOrEmpty(r.dishName))
            {
                sb.Append("Plating (").Append(r.dishName).Append("): <b>").Append(r.platingScore).Append("/100</b>  <size=80%>cooked ").Append(r.donenessScore)
                  .Append(" · arranged ").Append(r.arrangementScore).Append(" · hot ").Append(r.hotnessScore).Append(" (").Append(r.servedTempC.ToString("0")).Append("°C)</size>\n");
            }
            if (r.tasteLabel != "-")
            {
                string tc = r.tasteLabel == "Good" ? "#7CDB8A" : r.tasteLabel == "Bland" ? "#FFD27A" : "#FF7A7A";
                sb.Append("Taste test: <color=").Append(tc).Append("><b>").Append(r.tasteLabel.ToUpper()).Append("</b></color> <size=80%>(").Append(r.saltDoses.ToString("0.0")).Append(" salt shakes, ").Append(r.tasteScore).Append("/100)</size>\n");
            }
            {
                // Mess: cleanliness %, the penalty and what caused it
                string cc = r.cleanliness >= 80f ? "#7CDB8A" : r.cleanliness >= 50f ? "#FFD27A" : "#FF7A7A";
                sb.Append("Cleanliness: <color=").Append(cc).Append("><b>").Append(r.cleanliness.ToString("0")).Append("%</b></color>");
                if (r.messPenalty > 0)
                {
                    sb.Append("    Mess: <b>-").Append(r.messPenalty).Append(" pts</b>");
                    if (r.accuracy >= 0f) sb.Append("  <size=80%>(").Append(r.cookingScore).Append(" - ").Append(r.messPenalty).Append(")</size>");
                }
                sb.Append("\n");
                if (!string.IsNullOrEmpty(r.messBreakdown)) sb.Append("<size=80%><color=#BBBBBB>").Append(r.messBreakdown).Append("</color></size>\n");
            }
            sb.Append("\n");
            for (int i = 0; i < r.steps.Count; i++)
            {
                var s = r.steps[i];
                string text = s.instruction.Length > 52 ? s.instruction.Substring(0, 50) + "..." : s.instruction;
                if (s.completed) sb.Append("<color=#7CDB8A>[OK] ").Append(text).Append("  <size=80%>").Append(RuntimeUI.FormatTime(s.completedAt)).Append("</size></color>\n");
                else sb.Append("<color=#FF7A7A>[--] ").Append(text).Append("</color>\n");
            }
            if (best != null) sb.Append("\n<color=#BBBBBB>Best: ").Append(best.stars).Append("/3 stars, ").Append(RuntimeUI.FormatTime(best.timeTaken)).Append("</color>");

            var body = RuntimeUI.Text(root.transform, "Body", new Vector3(0, -0.01f, 0), new Vector2(w - 0.03f, h - 0.11f), 9, TextAlignmentOptions.TopLeft, 41);
            body.text = sb.ToString();

            if (photo != null)
            {
                // Photo of the plated dish, pinned to the right of the panel
                float ps = 0.15f;
                RuntimeUI.Quad(root.transform, "PhotoFrame", new Vector3(w / 2f + ps / 2f + 0.012f, h / 2f - ps / 2f - 0.01f, 0.004f), new Vector2(ps + 0.016f, ps + 0.03f), new Color(1f, 1f, 1f, 1f), 40);
                var pic = RuntimeUI.Quad(root.transform, "DishPhoto", new Vector3(w / 2f + ps / 2f + 0.012f, h / 2f - ps / 2f - 0.004f, 0.002f), new Vector2(ps, ps), Color.white, 41);
                var rend = pic.GetComponentInChildren<Renderer>();
                var sh = Shader.Find("Universal Render Pipeline/Unlit"); if (sh == null) sh = Shader.Find("Unlit/Texture");
                if (rend != null && sh != null)
                {
                    int q = rend.sharedMaterial != null ? rend.sharedMaterial.renderQueue : 3000;
                    var m = new Material(sh) { mainTexture = photo, renderQueue = q };
                    rend.material = m;
                }
                var cap = RuntimeUI.Text(root.transform, "PhotoCaption", new Vector3(w / 2f + ps / 2f + 0.012f, h / 2f - ps - 0.018f, 0), new Vector2(ps, 0.015f), 7f, TextAlignmentOptions.Center, 42);
                cap.text = "<color=#333333><b>Your dish</b></color>";
            }

            float by = -h / 2f + 0.03f;
            if (onFreePlay == null)
            {
                RuntimeUI.Button(root.transform, "Retry", new Vector3(-0.08f, by, 0), new Vector2(0.13f, 0.042f), RuntimeUI.ButtonColor, () => { Hide(); onRetry?.Invoke(); }, 13, 42);
                RuntimeUI.Button(root.transform, "Close", new Vector3(0.08f, by, 0), new Vector2(0.13f, 0.042f), RuntimeUI.NeutralColor, () => { Hide(); onClose?.Invoke(); }, 13, 42);
            }
            else
            {
                // Retry clears the table; Free Play keeps your dish and lets you carry on cooking; Close just leaves it there
                RuntimeUI.Button(root.transform, "Retry", new Vector3(-0.105f, by, 0), new Vector2(0.095f, 0.042f), RuntimeUI.ButtonColor, () => { Hide(); onRetry?.Invoke(); }, 12, 42);
                RuntimeUI.Button(root.transform, "Free Play", new Vector3(0f, by, 0), new Vector2(0.095f, 0.042f), RuntimeUI.ButtonColor, () => { Hide(); onFreePlay.Invoke(); }, 12, 42);
                RuntimeUI.Button(root.transform, "Close", new Vector3(0.105f, by, 0), new Vector2(0.095f, 0.042f), RuntimeUI.NeutralColor, () => { Hide(); onClose?.Invoke(); }, 12, 42);
            }
        }

        public void Hide()
        {
            if (root != null) Destroy(root);
            root = null;
        }
    }
}
