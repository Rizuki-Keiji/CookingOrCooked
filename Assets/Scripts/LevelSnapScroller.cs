using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class LevelSnapScroller : MonoBehaviour, IBeginDragHandler, IEndDragHandler
{
    [Header("References")]
    public ScrollRect scrollRect;
    public RectTransform viewport;
    public RectTransform content;
    public CanvasGroup[] levelItems;

    [Header("Animation Settings")]
    [Tooltip("How fast it snaps to the center")]
    public float snapSpeed = 10f;
    [Tooltip("Distance in canvas pixels before an item is fully faded/shrunk")]
    public float fadeDistance = 100f;
    [Tooltip("Opacity of the items on the edge (Set to 0 to make them invisible)")]
    public float minAlpha = 0f;
    [Tooltip("Size of the items on the edge")]
    public float inactiveScale = 0.8f;
    [Tooltip("Scroll speed below which snapping starts")]
    public float snapVelocityThreshold = 50f;
    [Tooltip("Stop snapping when this close to center (canvas units)")]
    public float snapTolerance = 0.5f;
    [Tooltip("Only items at least this visible can be pressed. FIX: faded neighbours (alpha ~0.2) could be poked by accident.")]
    public float pressableAlpha = 0.6f;

    private bool isDragging = false;
    private bool isSnapping = false;
    private int closestItemIndex = 0;

    public int CurrentIndex => closestItemIndex;
    public bool IsDragging => isDragging;
    public bool IsSettled => !isDragging && !isSnapping && scrollRect != null && scrollRect.velocity.magnitude < snapVelocityThreshold;
    float lastDragEnd = -10f;
    public float TimeSinceDrag => isDragging ? 0f : Time.unscaledTime - lastDragEnd;

    public int IndexOf(Transform t)
    {
        if (levelItems == null) return -1;
        for (int i = 0; i < levelItems.Length; i++) if (levelItems[i] != null && levelItems[i].transform == t) return i;
        return -1;
    }

    // Scroll so this item is in the middle (used when the player taps a neighbour)
    public void SnapTo(int index)
    {
        if (levelItems == null || index < 0 || index >= levelItems.Length || levelItems[index] == null) return;
        if (scrollRect != null) scrollRect.StopMovement();
        closestItemIndex = index;
        forcedIndex = index;
        isSnapping = true;
    }
    int forcedIndex = -1;

    void Update()
    {
        if (levelItems == null || levelItems.Length == 0 || content == null || viewport == null || scrollRect == null) return;

        float centerPointLocalY = content.InverseTransformPoint(viewport.position).y;
        float minDistance = float.MaxValue;

        for (int i = 0; i < levelItems.Length; i++)
        {
            if (levelItems[i] == null) continue;
            float itemLocalY = levelItems[i].transform.localPosition.y;
            float distance = Mathf.Abs(centerPointLocalY - itemLocalY);

            float fadeRatio = fadeDistance > 0f ? Mathf.Clamp01(distance / fadeDistance) : 0f;
            levelItems[i].alpha = Mathf.Lerp(1f, minAlpha, fadeRatio);

            float scale = Mathf.Lerp(1f, inactiveScale, fadeRatio);
            levelItems[i].transform.localScale = new Vector3(scale, scale, scale);
            levelItems[i].blocksRaycasts = levelItems[i].alpha >= pressableAlpha;

            if (distance < minDistance)
            {
                minDistance = distance;
                closestItemIndex = i;
            }
        }

        if (forcedIndex >= 0 && forcedIndex < levelItems.Length && levelItems[forcedIndex] != null)
        {
            closestItemIndex = forcedIndex;
            minDistance = Mathf.Abs(centerPointLocalY - levelItems[forcedIndex].transform.localPosition.y);
            if (minDistance <= snapTolerance) forcedIndex = -1;
        }

        if (isDragging) return;

        // Start snapping once momentum is low enough
        if (!isSnapping && scrollRect.velocity.magnitude < snapVelocityThreshold && minDistance > snapTolerance)
        {
            scrollRect.StopMovement(); // FIX: stop inertia so it no longer fights the snap (jitter)
            isSnapping = true;
        }

        if (isSnapping && levelItems[closestItemIndex] != null)
        {
            float offset = centerPointLocalY - levelItems[closestItemIndex].transform.localPosition.y;
            Vector2 pos = content.anchoredPosition;

            if (Mathf.Abs(offset) <= snapTolerance)
            {
                // FIX: finish exactly on center and stop updating every frame
                content.anchoredPosition = new Vector2(pos.x, pos.y + offset);
                isSnapping = false;
            }
            else
            {
                float targetY = pos.y + offset;
                content.anchoredPosition = new Vector2(pos.x, Mathf.Lerp(pos.y, targetY, Time.deltaTime * snapSpeed));
            }
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        isDragging = true;
        forcedIndex = -1;
        MenuInteraction.Touch();
        isSnapping = false;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
        lastDragEnd = Time.unscaledTime;
        MenuInteraction.Touch();
    }
}
