using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using System.Collections;

public class PhysicalMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("UI Elements")]
    public RectTransform buttonBackground;
    public TextMeshProUGUI labelText;

    [Header("Sub Menu Elements")]
    public RectTransform subMenuPanel;
    public float subMenuGap = 20f;

    [Header("Animation Settings")]
    public float collapsedWidth = 100f;
    public float padding = 30f;
    public float stretchOffset = 50f;
    public float animSpeed = 0.15f;

    [Header("Glow Settings")]
    public Color normalColor = new Color(1f, 1f, 1f, 0.60f);
    [Tooltip("HDR is off on Quest, so values above 1 are clamped. Use a visible tint/alpha change.")]
    public Color glowColor = new Color(0.55f, 0.85f, 1f, 1f);
    [Tooltip("Physical squish while pressed")]
    public float pressedScale = 0.94f;

    [Header("Button Event")]
    public UnityEvent onClick;

    [HideInInspector]
    public bool isToggled = false;

    private Coroutine hoverCoroutine;
    private float calculatedExpandedWidth;
    private bool isInitialized = false;
    private Image bgImage;
    private Vector3 bgOriginalScale = Vector3.one;

    private Vector2 expandedSubMenuSize;
    // FIX: poke + ray (and both hands) are separate pointers. Count them so one pointer leaving
    // does not collapse the button while another is still on it (flicker).
    private readonly System.Collections.Generic.HashSet<int> hoveringPointers = new System.Collections.Generic.HashSet<int>();
    private float lastClickTime = -10f;
    [Tooltip("Ignore a second click within this time (stops open-then-instantly-close double presses)")]
    public float clickCooldown = 0.35f;
    private CanvasGroup subMenuCanvasGroup;

    void Start()
    {
        // FIX: fail safely when a slot is left empty in the Inspector
        if (buttonBackground == null)
        {
            Debug.LogWarning($"{name}: PhysicalMenuButton has no Button Background assigned. Disabling.", this);
            enabled = false;
            return;
        }

        bgImage = buttonBackground.GetComponent<Image>();
        // FIX (menu shrinking): this used to read buttonBackground.localScale here. Start() runs the first
        // time the menu opens, exactly when UIAnimation has just set every button's scale to 0 for the
        // pop-in animation. So the "original" scale was saved as 0 (or a tiny mid-animation value) and every
        // poke / hover-exit shrank the button to that size. The rest scale of a menu button is always 1.
        bgOriginalScale = Vector3.one;
        if (bgImage != null) bgImage.color = normalColor;

        calculatedExpandedWidth = collapsedWidth + padding + stretchOffset;
        if (labelText != null)
        {
            labelText.ForceMeshUpdate();
            calculatedExpandedWidth += labelText.preferredWidth;
        }

        if (subMenuPanel != null)
        {
            expandedSubMenuSize = subMenuPanel.sizeDelta;
            subMenuCanvasGroup = subMenuPanel.GetComponent<CanvasGroup>();
            if (subMenuCanvasGroup == null)
                subMenuCanvasGroup = subMenuPanel.gameObject.AddComponent<CanvasGroup>();

            subMenuCanvasGroup.alpha = 0f;
            subMenuPanel.sizeDelta = Vector2.zero;
            subMenuPanel.gameObject.SetActive(false);
        }

        ResetState();
        isInitialized = true;
    }

    void OnDisable()
    {
        if (!isInitialized) return;
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = null;
        for (int i = 0; i < hoveringPointers.Count; i++) MenuInteraction.HoverExit();
        hoveringPointers.Clear();
        ResetState();
        isToggled = false;
        if (bgImage != null) bgImage.color = normalColor;
        if (buttonBackground != null) buttonBackground.localScale = bgOriginalScale;
        if (subMenuPanel != null)
        {
            subMenuPanel.sizeDelta = Vector2.zero;
            if (subMenuCanvasGroup != null) subMenuCanvasGroup.alpha = 0f;
            subMenuPanel.gameObject.SetActive(false);
        }
    }

    private void ResetState()
    {
        if (buttonBackground != null) buttonBackground.sizeDelta = new Vector2(collapsedWidth, buttonBackground.sizeDelta.y);
        if (labelText != null)
        {
            Color c = labelText.color;
            c.a = 0f;
            labelText.color = c;
        }
    }

    // --- HOVER ---
    public void OnPointerEnter(PointerEventData eventData)
    {
        bool first = hoveringPointers.Count == 0;
        if (hoveringPointers.Add(eventData.pointerId)) MenuInteraction.HoverEnter();
        if (!isInitialized || isToggled || !first) return;
        StartAnim(calculatedExpandedWidth, 1f, false);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (hoveringPointers.Remove(eventData.pointerId)) MenuInteraction.HoverExit();
        if (!isInitialized) return;
        if (hoveringPointers.Count > 0) return; // another pointer is still on this button
        // FIX: restore press visuals if the finger slides off while pressed
        if (bgImage != null) bgImage.color = normalColor;
        if (buttonBackground != null) buttonBackground.localScale = bgOriginalScale;
        if (isToggled) return;
        StartAnim(collapsedWidth, 0f, false);
    }

    // --- PRESS FEEDBACK ---
    public void OnPointerDown(PointerEventData eventData)
    {
        MenuInteraction.Touch();
        if (bgImage != null) bgImage.color = glowColor;
        if (buttonBackground != null) buttonBackground.localScale = bgOriginalScale * pressedScale;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (bgImage != null) bgImage.color = normalColor;
        if (buttonBackground != null) buttonBackground.localScale = bgOriginalScale;
    }

    // --- CLICK ---
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!isInitialized) return;
        MenuInteraction.Touch();
        if (Time.unscaledTime - lastClickTime < clickCooldown) return;
        lastClickTime = Time.unscaledTime;
        if (!isToggled) OpenMenu();
        else CloseMenu();
    }

    public void OpenMenu()
    {
        if (!isInitialized) return;
        isToggled = true;

        if (transform.parent != null)
        {
            PhysicalMenuButton[] siblings = transform.parent.GetComponentsInChildren<PhysicalMenuButton>();
            foreach (PhysicalMenuButton sibling in siblings)
            {
                if (sibling != this && sibling.isToggled) sibling.CloseMenu();
            }
        }

        if (subMenuPanel != null)
        {
            float newXPosition = buttonBackground.anchoredPosition.x + calculatedExpandedWidth + subMenuGap;
            subMenuPanel.anchoredPosition = new Vector2(newXPosition, buttonBackground.anchoredPosition.y);
        }

        StartAnim(calculatedExpandedWidth, 1f, true);
        onClick?.Invoke();
    }

    public void CloseMenu()
    {
        if (!isInitialized) return;
        isToggled = false;
        StartAnim(collapsedWidth, 0f, false);
    }

    private void StartAnim(float width, float alpha, bool openSub)
    {
        if (!isActiveAndEnabled) return; // coroutines can't start on inactive objects
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(width, alpha, openSub));
    }

    private IEnumerator AnimateButton(float targetWidth, float targetAlpha, bool openSubMenu)
    {
        float startWidth = buttonBackground.sizeDelta.x;
        float startAlpha = labelText != null ? labelText.color.a : 0f;

        Vector2 subStartSize = Vector2.zero, subTargetSize = Vector2.zero;
        float subStartAlpha = 0f, subTargetAlpha = 0f;
        bool hasSub = subMenuPanel != null && subMenuCanvasGroup != null;

        if (hasSub)
        {
            subStartSize = subMenuPanel.sizeDelta;
            subStartAlpha = subMenuCanvasGroup.alpha;
            subTargetSize = openSubMenu ? expandedSubMenuSize : Vector2.zero;
            subTargetAlpha = openSubMenu ? 1f : 0f;
            if (openSubMenu) subMenuPanel.gameObject.SetActive(true);
        }

        float time = 0f;
        float duration = Mathf.Max(0.0001f, animSpeed);
        while (time < duration)
        {
            time += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, time / duration);

            buttonBackground.sizeDelta = new Vector2(Mathf.Lerp(startWidth, targetWidth, t), buttonBackground.sizeDelta.y);
            if (labelText != null)
            {
                Color c = labelText.color;
                c.a = Mathf.Lerp(startAlpha, targetAlpha, t);
                labelText.color = c;
            }
            if (hasSub)
            {
                subMenuPanel.sizeDelta = Vector2.Lerp(subStartSize, subTargetSize, t);
                subMenuCanvasGroup.alpha = Mathf.Lerp(subStartAlpha, subTargetAlpha, t);
            }
            yield return null;
        }

        buttonBackground.sizeDelta = new Vector2(targetWidth, buttonBackground.sizeDelta.y);
        if (labelText != null)
        {
            Color finalC = labelText.color;
            finalC.a = targetAlpha;
            labelText.color = finalC;
        }
        if (hasSub)
        {
            subMenuPanel.sizeDelta = subTargetSize;
            subMenuCanvasGroup.alpha = subTargetAlpha;
            if (!openSubMenu) subMenuPanel.gameObject.SetActive(false);
        }
        hoverCoroutine = null;
    }
}
