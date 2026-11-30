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
    public float cascadeDelay = 0.05f;
    public float slideSpeed = 12f;
    public float spawnOffset = 60f; 

    [Header("Close Animation (Dynamic Swipe)")]
    public float closeSwipeDistance = 500f;
    public float closeSpeed = 15f;

    private CanvasGroup canvasGroup;
    private RectTransform panelRect;
    private Vector2 originalPanelPos;
    private Coroutine currentAnimation;

    void Awake()
    {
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

    // Now accepts a Vector2 direction from the Sensor!
    public void PlayCloseAnimation(Vector2 swipeDirection, System.Action onComplete)
    {
        StopAllCoroutines();
        currentAnimation = StartCoroutine(SwipeCloseRoutine(swipeDirection, onComplete));
    }

    private IEnumerator CascadeOpenRoutine()
    {
        canvasGroup.alpha = 1f;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
        panelRect.anchoredPosition = originalPanelPos;

        Vector2[] targetPositions = new Vector2[menuButtons.Length];
        for (int i = 0; i < menuButtons.Length; i++)
        {
            if (menuButtons[i] == null) continue;
            targetPositions[i] = new Vector2(0, startY - (i * spacing));
            menuButtons[i].anchoredPosition = new Vector2(0, targetPositions[i].y + spawnOffset);
            menuButtons[i].localScale = Vector3.zero;
        }

        for (int i = 0; i < menuButtons.Length; i++)
        {
            if (menuButtons[i] != null) StartCoroutine(AnimateButtonIn(menuButtons[i], targetPositions[i]));
            yield return new WaitForSeconds(cascadeDelay);
        }
    }

    private IEnumerator AnimateButtonIn(RectTransform btn, Vector2 targetPos)
    {
        while (Vector3.Distance(btn.localScale, Vector3.one) > 0.01f || Vector2.Distance(btn.anchoredPosition, targetPos) > 0.1f)
        {
            btn.localScale = Vector3.Lerp(btn.localScale, Vector3.one, Time.deltaTime * slideSpeed);
            btn.anchoredPosition = Vector2.Lerp(btn.anchoredPosition, targetPos, Time.deltaTime * slideSpeed);
            yield return null;
        }
        btn.localScale = Vector3.one;
        btn.anchoredPosition = targetPos;
    }

    private IEnumerator SwipeCloseRoutine(Vector2 direction, System.Action onComplete)
    {
        // Multiply the exact swipe direction by the close distance
        Vector2 targetPos = originalPanelPos + (direction * closeSwipeDistance);
        // FIX: a closing menu could still be pressed (a mission could start twice)
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        
        while (canvasGroup.alpha > 0.05f)
        {
            panelRect.anchoredPosition = Vector2.Lerp(panelRect.anchoredPosition, targetPos, Time.deltaTime * closeSpeed);
            canvasGroup.alpha = Mathf.Lerp(canvasGroup.alpha, 0f, Time.deltaTime * closeSpeed);
            yield return null;
        }
        
        canvasGroup.alpha = 0f;
        onComplete?.Invoke(); 
    }
}