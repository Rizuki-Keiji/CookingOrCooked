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

    private bool isDragging = false;
    private int closestItemIndex = 0;

    void Update()
    {
        if (levelItems == null || levelItems.Length == 0) return;
        float centerPointLocalY = content.InverseTransformPoint(viewport.position).y;
        float minDistance = float.MaxValue;

        for (int i = 0; i < levelItems.Length; i++)
        {
            float itemLocalY = levelItems[i].transform.localPosition.y;
            float distance = Mathf.Abs(centerPointLocalY - itemLocalY);

            // Calculate the fade and scale ratios
            float fadeRatio = Mathf.Clamp01(distance / fadeDistance);
            
            // Fade to 0% opacity
            levelItems[i].alpha = Mathf.Lerp(1f, minAlpha, fadeRatio);
            
            // Shrink the item
            float scale = Mathf.Lerp(1f, inactiveScale, fadeRatio);
            levelItems[i].transform.localScale = new Vector3(scale, scale, scale);
            levelItems[i].blocksRaycasts = levelItems[i].alpha > 0.05f;
            if (distance < minDistance)
            {
                minDistance = distance;
                closestItemIndex = i;
            }
        }

        if (!isDragging && scrollRect.velocity.magnitude < 50f)
        {
            // Calculate how far the content needs to shift to perfectly center the closest item
            float targetY = content.anchoredPosition.y + (centerPointLocalY - levelItems[closestItemIndex].transform.localPosition.y);
            Vector2 targetPos = new Vector2(content.anchoredPosition.x, targetY);
            content.anchoredPosition = Vector2.Lerp(content.anchoredPosition, targetPos, Time.deltaTime * snapSpeed);
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        isDragging = true;
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
    }
}