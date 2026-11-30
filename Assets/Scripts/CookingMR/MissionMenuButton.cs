using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CookingMR
{
    // FIX for the mission list: with a poking finger the hand always wobbles a little, which the
    // ScrollRect took as a drag and the click was thrown away (or a faded neighbour got pressed).
    // This button forwards drags to the scroll view itself, so a press still counts if the list
    // barely moved, and it only fires for the item that is visible in the middle.
    public class MissionMenuButton : MonoBehaviour, IPointerDownHandler, IPointerClickHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public int missionIndex;
        public Action<int> onPress;
        [Tooltip("How far the list may scroll during a press and still count as a press (canvas units)")]
        public float maxScrollForPress = 30f;
        public float repeatBlock = 0.8f;

        ScrollRect scroll;
        LevelSnapScroller snapper;
        CanvasGroup group;
        float downContentY;
        float lastFire = -10f;

        void Awake()
        {
            scroll = GetComponentInParent<ScrollRect>(true);
            snapper = GetComponentInParent<LevelSnapScroller>(true);
            group = GetComponent<CanvasGroup>();
        }

        float ContentY => scroll != null && scroll.content != null ? scroll.content.anchoredPosition.y : 0f;

        public void OnPointerDown(PointerEventData e) { downContentY = ContentY; MenuInteraction.Touch(); }

        public void OnPointerClick(PointerEventData e)
        {
            MenuInteraction.Touch();
            if (Time.unscaledTime - lastFire < repeatBlock) return;
            if (Mathf.Abs(ContentY - downContentY) > maxScrollForPress) return; // it was a scroll, not a press
            if (group != null && snapper != null && group.alpha < snapper.pressableAlpha) return;
            if (snapper != null)
            {
                int idx = snapper.IndexOf(transform);
                if (idx >= 0 && idx != snapper.CurrentIndex) { snapper.SnapTo(idx); return; }
            }
            lastFire = Time.unscaledTime;
            onPress?.Invoke(missionIndex);
        }

        // Forward dragging to the scroll view so scrolling still works when the drag starts on a button
        public void OnInitializePotentialDrag(PointerEventData e) { if (scroll != null) scroll.OnInitializePotentialDrag(e); }
        public void OnBeginDrag(PointerEventData e) { if (scroll != null) scroll.OnBeginDrag(e); if (snapper != null) snapper.OnBeginDrag(e); }
        public void OnDrag(PointerEventData e) { if (scroll != null) scroll.OnDrag(e); }
        public void OnEndDrag(PointerEventData e) { if (scroll != null) scroll.OnEndDrag(e); if (snapper != null) snapper.OnEndDrag(e); }
    }
}
