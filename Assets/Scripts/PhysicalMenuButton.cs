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
    public Color glowColor = new Color(1.2f, 1.2f, 1.2f, 1f);

    [Header("Button Event")]
    public UnityEvent onClick;

    [HideInInspector] 
    public bool isToggled = false; 

    private Coroutine hoverCoroutine;
    private float calculatedExpandedWidth;
    private bool isInitialized = false;
    private Image bgImage;
    
    // Submenu Animation Variables
    private Vector2 expandedSubMenuSize;
    private CanvasGroup subMenuCanvasGroup;

    void Start()
    {
        bgImage = buttonBackground.GetComponent<Image>();
        if (bgImage != null) bgImage.color = normalColor;

        if (labelText != null) 
        {
            labelText.ForceMeshUpdate(); 
            calculatedExpandedWidth = collapsedWidth + labelText.preferredWidth + padding + stretchOffset;
        }

        // Setup Submenu for smooth expanding
        if (subMenuPanel != null)
        {
            expandedSubMenuSize = subMenuPanel.sizeDelta; // Memorize target size
            
            // Add a CanvasGroup automatically if missing (for smooth fading)
            subMenuCanvasGroup = subMenuPanel.GetComponent<CanvasGroup>();
            if (subMenuCanvasGroup == null) 
                subMenuCanvasGroup = subMenuPanel.gameObject.AddComponent<CanvasGroup>();

            subMenuCanvasGroup.alpha = 0f;
            subMenuPanel.sizeDelta = Vector2.zero; // Start collapsed
            subMenuPanel.gameObject.SetActive(false);
        }

        ResetState();
        isInitialized = true;
    }

    void OnDisable()
    {
        if (isInitialized)
        {
            if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
            ResetState();
            isToggled = false;
            if (subMenuPanel != null)
            {
                subMenuPanel.sizeDelta = Vector2.zero;
                if (subMenuCanvasGroup != null) subMenuCanvasGroup.alpha = 0f;
                subMenuPanel.gameObject.SetActive(false);
            }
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

    // --- HOVER ANIMATION ---
    public void OnPointerEnter(PointerEventData eventData)
    {
        if (isToggled) return; 
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(calculatedExpandedWidth, 1f, false));
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (isToggled) return; 
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(collapsedWidth, 0f, false));
    }

    // --- DEPTH POKE GLOW ---
    public void OnPointerDown(PointerEventData eventData)
    {
        if (bgImage != null) bgImage.color = glowColor;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (bgImage != null) bgImage.color = normalColor;
    }

    // --- CLICK ROUTER ---
    public void OnPointerClick(PointerEventData eventData)
    {
        if (!isToggled) OpenMenu();
        else CloseMenu();
    }

    // --- ACCORDION LOGIC ---
    public void OpenMenu()
    {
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
            // Position it before expanding
            float newXPosition = buttonBackground.anchoredPosition.x + calculatedExpandedWidth + subMenuGap;
            subMenuPanel.anchoredPosition = new Vector2(newXPosition, buttonBackground.anchoredPosition.y);
        }

        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(calculatedExpandedWidth, 1f, true));

        onClick?.Invoke();
    }

    public void CloseMenu()
    {
        isToggled = false;
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(collapsedWidth, 0f, false));
    }

    // --- SMOOTH TWEEN (Updated for Submenus) ---
    private IEnumerator AnimateButton(float targetWidth, float targetAlpha, bool openSubMenu) 
    {
        float startWidth = buttonBackground.sizeDelta.x;
        float startAlpha = labelText.color.a;
        
        Vector2 subStartSize = Vector2.zero;
        float subStartAlpha = 0f;
        Vector2 subTargetSize = Vector2.zero;
        float subTargetAlpha = 0f;

        if (subMenuPanel != null)
        {
            subStartSize = subMenuPanel.sizeDelta;
            subStartAlpha = subMenuCanvasGroup.alpha;
            
            subTargetSize = openSubMenu ? expandedSubMenuSize : Vector2.zero;
            subTargetAlpha = openSubMenu ? 1f : 0f;

            if (openSubMenu) subMenuPanel.gameObject.SetActive(true);
        }

        float time = 0f;

        while (time < animSpeed) 
        {
            time += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, time / animSpeed); 
            
            // Animate Main Button
            buttonBackground.sizeDelta = new Vector2(Mathf.Lerp(startWidth, targetWidth, t), buttonBackground.sizeDelta.y);
            Color c = labelText.color;
            c.a = Mathf.Lerp(startAlpha, targetAlpha, t);
            labelText.color = c;

            // Animate Submenu
            if (subMenuPanel != null)
            {
                subMenuPanel.sizeDelta = Vector2.Lerp(subStartSize, subTargetSize, t);
                subMenuCanvasGroup.alpha = Mathf.Lerp(subStartAlpha, subTargetAlpha, t);
            }

            yield return null;
        }
        
        buttonBackground.sizeDelta = new Vector2(targetWidth, buttonBackground.sizeDelta.y);
        Color finalC = labelText.color;
        finalC.a = targetAlpha;
        labelText.color = finalC;

        if (subMenuPanel != null)
        {
            subMenuPanel.sizeDelta = subTargetSize;
            subMenuCanvasGroup.alpha = subTargetAlpha;
            if (!openSubMenu) subMenuPanel.gameObject.SetActive(false);
        }
    }
}