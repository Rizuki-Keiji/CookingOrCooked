using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class DepthGlowButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
{
    private Image buttonImage;
    private Color originalColor;
    
    [Header("Glow Settings")]
    public Color glowColor = new Color(1.2f, 1.2f, 1.2f, 1f); // HDR White/Glow
    
    [Header("Action Logic")]
    public UnityEvent onReleaseAction;

    void Start()
    {
        buttonImage = GetComponent<Image>();
        originalColor = buttonImage.color;
    }

    // 1. Triggered when the finger pushes DEEP ENOUGH (crosses the Canvas Z-plane)
    public void OnPointerDown(PointerEventData eventData)
    {
        buttonImage.color = glowColor;
        // Optional: Add a subtle scale down here for physical squish feedback
    }

    // 2. Triggered when the finger pulls back OUT of the Canvas plane
    public void OnPointerUp(PointerEventData eventData)
    {
        buttonImage.color = originalColor;
    }

    // 3. Triggered immediately after OnPointerUp, executing your button logic
    public void OnPointerClick(PointerEventData eventData)
    {
        Debug.Log("Button was successfully pushed and released!");
        onReleaseAction?.Invoke();
    }
}