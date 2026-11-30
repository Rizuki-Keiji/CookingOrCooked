using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace CookingMR
{
    // "What do you want to do?" popup shown when two items touch.
    public class ActionPopup : MonoBehaviour
    {
        public float autoCloseSeconds = 12f;
        public float maxSeparation = 0.45f;

        GameObject root;
        CookingItem itemA, itemB;
        float openedAt;
        public bool IsOpen => root != null && root.activeSelf;

        public void Show(CookingItem a, CookingItem b, List<string> options, Action<string> onChoose)
        {
            Hide();
            itemA = a; itemB = b; openedAt = Time.time;

            var head = RuntimeUI.Head();
            Vector3 mid = (a.transform.position + b.transform.position) * 0.5f;
            Vector3 toHead = head != null ? (head.position - mid) : Vector3.back;
            toHead.y = 0; toHead = toHead.sqrMagnitude > 1e-4f ? toHead.normalized : Vector3.back;
            Vector3 pos = mid + Vector3.up * 0.14f + toHead * 0.08f;

            root = new GameObject("ActionPopup");
            root.transform.position = pos;
            root.transform.rotation = head != null ? RuntimeUI.FaceViewerFlat(pos, head.position) : Quaternion.identity;

            float bw = 0.13f, bh = 0.04f, gap = 0.008f;
            int rows = options.Count + 1;
            float h = 0.045f + rows * (bh + gap) + 0.01f;
            RuntimeUI.Quad(root.transform, "BG", new Vector3(0, -h / 2f + 0.03f, 0.004f), new Vector2(bw + 0.03f, h), RuntimeUI.PanelColor, 0);
            var title = RuntimeUI.Text(root.transform, "Title", new Vector3(0, 0.012f, -0.001f), new Vector2(bw + 0.02f, 0.03f), 11, TextAlignmentOptions.Center, 5);
            title.text = $"<b>{a.DisplayName} + {b.DisplayName}</b>";

            float y = -0.025f;
            foreach (var opt in options)
            {
                string choice = opt;
                RuntimeUI.Button(root.transform, opt, new Vector3(0, y, 0), new Vector2(bw, bh), RuntimeUI.ButtonColor, () =>
                {
                    Hide();
                    onChoose?.Invoke(choice);
                }, 13);
                y -= bh + gap;
            }
            RuntimeUI.Button(root.transform, "Cancel", new Vector3(0, y, 0), new Vector2(bw, bh), RuntimeUI.NeutralColor, Hide, 12);
        }

        public void Hide()
        {
            if (root != null) Destroy(root);
            root = null; itemA = itemB = null;
        }

        void Update()
        {
            if (!IsOpen) return;
            if (itemA == null || itemB == null || Time.time - openedAt > autoCloseSeconds ||
                Vector3.Distance(itemA.transform.position, itemB.transform.position) > maxSeparation)
                Hide();
        }
    }
}
