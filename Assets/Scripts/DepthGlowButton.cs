using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Image))]
public class DepthGlowButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IPointerExitHandler
{
    private Image buttonImage;
    private Color originalColor;
    private Vector3 originalScale;
    private bool isPressed;

    [Header("Glow Settings")]
    [Tooltip("HDR is off on Quest, so values above 1 are clamped. Use a visible tint instead of 1.2 white.")]
    public Color glowColor = new Color(0.55f, 0.85f, 1f, 1f);

    [Tooltip("Physical squish while pressed, so the press is visible even without HDR glow")]
    public float pressedScale = 0.92f;

    [Header("Action Logic")]
    public UnityEvent onReleaseAction;

    void Awake()
    {
        buttonImage = GetComponent<Image>();
        originalColor = buttonImage.color;
        originalScale = transform.localScale;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        buttonImage.color = glowColor;
        transform.localScale = originalScale * pressedScale;
    }

    public void OnPointerUp(PointerEventData eventData) { ResetVisual(); }

    // FIX: if the finger slides off while pressed, restore the button
    public void OnPointerExit(PointerEventData eventData) { if (isPressed) ResetVisual(); }

    void OnDisable() { if (buttonImage != null) ResetVisual(); }

    public void OnPointerClick(PointerEventData eventData)
    {
        onReleaseAction?.Invoke();
    }

    private void ResetVisual()
    {
        isPressed = false;
        buttonImage.color = originalColor;
        transform.localScale = originalScale;
    }
}
