using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
using System.Collections;

public class MenuButtonHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler 
{
    [Header("UI Elements")]
    public RectTransform buttonBackground; // Drag Play_Button here
    public TextMeshProUGUI labelText;      // Drag Button_Label here

    [Header("Settings")]
    public float collapsedWidth = 100f; // Width of your perfect circle
    public float padding = 30f;         // Extra space after the text
    public float stretchOffset = 50f;
    public float animSpeed = 0.15f;     // Sped up slightly for VR responsiveness

    private Coroutine hoverCoroutine;
    private float calculatedExpandedWidth;
    private bool isInitialized = false;

    void Start() 
    {
        InitializeButton();
    }

    // This ensures the button completely resets its size and text alpha 
    // when the menu is swiped closed, so it's perfectly circular the next time you open it.
    void OnDisable()
    {
        if (isInitialized)
        {
            if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
            ResetState();
        }
    }

    private void InitializeButton()
    {
        if (labelText != null) 
        {
            // Force TMP to calculate its invisible mesh to get the true width
            labelText.ForceMeshUpdate(); 
            calculatedExpandedWidth = collapsedWidth + labelText.preferredWidth + padding + stretchOffset;
        }
        ResetState();
        isInitialized = true;
    }

    private void ResetState()
    {
        if (buttonBackground != null) 
        {
            buttonBackground.sizeDelta = new Vector2(collapsedWidth, buttonBackground.sizeDelta.y);
        }
        if (labelText != null) 
        {
            Color c = labelText.color;
            c.a = 0f;
            labelText.color = c;
        }
    }

    public void OnPointerEnter(PointerEventData eventData) 
    {
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(calculatedExpandedWidth, 1f));
    }

    public void OnPointerExit(PointerEventData eventData) 
    {
        if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
        hoverCoroutine = StartCoroutine(AnimateButton(collapsedWidth, 0f));
    }

    private IEnumerator AnimateButton(float targetWidth, float targetAlpha) 
    {
        float startWidth = buttonBackground.sizeDelta.x;
        float startAlpha = labelText.color.a;
        float time = 0f;

        while (time < animSpeed) 
        {
            time += Time.deltaTime;
            
            // Upgrade: Using SmoothStep instead of normal Lerp adds a subtle ease-in/ease-out
            // making the button expansion feel significantly more polished and "bouncy"
            float t = Mathf.SmoothStep(0f, 1f, time / animSpeed); 
            
            // Expand the background pill
            buttonBackground.sizeDelta = new Vector2(Mathf.Lerp(startWidth, targetWidth, t), buttonBackground.sizeDelta.y);
            
            // Fade the text
            Color c = labelText.color;
            c.a = Mathf.Lerp(startAlpha, targetAlpha, t);
            labelText.color = c;

            yield return null;
        }
        
        // Lock in final values
        buttonBackground.sizeDelta = new Vector2(targetWidth, buttonBackground.sizeDelta.y);
        Color finalC = labelText.color;
        finalC.a = targetAlpha;
        labelText.color = finalC;
    }
}