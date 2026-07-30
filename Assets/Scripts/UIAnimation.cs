using UnityEngine;
using System.Collections;

[RequireComponent(typeof(CanvasGroup))]
public class UIAnimation : MonoBehaviour
{
    [Header("Menu Buttons")]
    [Tooltip("Drag all your menu buttons here in order (top to bottom)")]
    public RectTransform[] menuButtons;
    public float spacing = 70f;
    [Tooltip("The Y position of the very top button")]
    public float startY = 300f; 

    [Header("Open Animation (Cascade)")]
    [Tooltip("Delay between each button appearing")]
    public float cascadeDelay = 0.05f;
    public float slideSpeed = 12f;
    [Tooltip("How far above their final slot they start sliding from")]
    public float spawnOffset = 60f; 

    [Header("Close Animation (Swipe Left)")]
    public float closeSwipeDistance = 500f;
    public float closeSpeed = 15f;

    private CanvasGroup canvasGroup;
    private RectTransform panelRect;
    private Vector2 originalPanelPos;
    private Coroutine currentAnimation;

    void Awake()
    {
        // RequireComponent ensures this is automatically added
        canvasGroup = GetComponent<CanvasGroup>();
        panelRect = GetComponent<RectTransform>();
        originalPanelPos = panelRect.anchoredPosition;
    }

    public void PlayOpenAnimation()
    {
        StopAllCoroutines();
        gameObject.SetActive(true);
        currentAnimation = StartCoroutine(CascadeOpenRoutine());
    }

    public void PlayCloseAnimation(System.Action onComplete)
    {
        StopAllCoroutines();
        currentAnimation = StartCoroutine(SwipeCloseRoutine(onComplete));
    }

    private IEnumerator CascadeOpenRoutine()
    {
        // Reset panel to starting position and full opacity
        canvasGroup.alpha = 1f;
        panelRect.anchoredPosition = originalPanelPos;

        // Pre-calculate positions and hide buttons
        Vector2[] targetPositions = new Vector2[menuButtons.Length];
        for (int i = 0; i < menuButtons.Length; i++)
        {
            // Calculate final resting spot
            targetPositions[i] = new Vector2(0, startY - (i * spacing));
            
            // Move it slightly up so it can drop down
            menuButtons[i].anchoredPosition = new Vector2(0, targetPositions[i].y + spawnOffset);
            
            // Set scale to 0 for a pop-in effect (or you can just use SetActive(false))
            menuButtons[i].localScale = Vector3.zero;
        }

        // Trigger each button one by one
        for (int i = 0; i < menuButtons.Length; i++)
        {
            StartCoroutine(AnimateButtonIn(menuButtons[i], targetPositions[i]));
            yield return new WaitForSeconds(cascadeDelay);
        }
    }

    private IEnumerator AnimateButtonIn(RectTransform btn, Vector2 targetPos)
    {
        while (Vector3.Distance(btn.localScale, Vector3.one) > 0.01f || Vector2.Distance(btn.anchoredPosition, targetPos) > 0.1f)
        {
            btn.localScale = Vector3.Lerp(btn.localScale, Vector3.one, Time.deltaTime * slideSpeed);
            btn.anchoredPosition = Vector2.Lerp(btn.anchoredPosition, targetPos, Time.deltaTime * slideSpeed);
            yield return null; // Wait for next frame
        }
        btn.localScale = Vector3.one;
        btn.anchoredPosition = targetPos;
    }

    private IEnumerator SwipeCloseRoutine(System.Action onComplete)
    {
        // Move the panel physically left
        Vector2 targetPos = originalPanelPos + new Vector2(-closeSwipeDistance, 0); 
        
        while (canvasGroup.alpha > 0.05f)
        {
            panelRect.anchoredPosition = Vector2.Lerp(panelRect.anchoredPosition, targetPos, Time.deltaTime * closeSpeed);
            canvasGroup.alpha = Mathf.Lerp(canvasGroup.alpha, 0f, Time.deltaTime * closeSpeed);
            yield return null;
        }
        
        canvasGroup.alpha = 0f;
        
        // This tells the sensor script that the animation is done and it is safe to disable the Canvas
        onComplete?.Invoke(); 
    }
}