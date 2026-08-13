using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Hands;
using TMPro;
using System.Collections;
using System.Collections.Generic;

public class PhysicalMenuButton : MonoBehaviour
{
    [Header("Physical Setup")]
    [Tooltip("Assign your XR Origin (VR). If empty, it will auto-find it.")]
    public Transform xrOrigin;
    
    [Header("Interaction Thresholds")]
    [Tooltip("How close the finger needs to be radially to hover (meters)")]
    public float hoverRadius = 0.06f; 
    [Tooltip("How far in front of the button hover begins (meters)")]
    public float hoverDistance = 0.05f; 
    [Tooltip("How deep the finger must push PAST the canvas surface to click (meters)")]
    public float pokeDepth = 0.015f; 
    [Tooltip("Prevents spam-clicking multiple times per second")]
    public float clickCooldown = 1.0f;

    [Header("UI Elements")]
    public RectTransform buttonBackground;
    public TextMeshProUGUI labelText;

    [Header("Animation Settings")]
    public float collapsedWidth = 100f;
    public float padding = 30f;
    public float stretchOffset = 50f;
    public float animSpeed = 0.15f;

    [Header("Button Event")]
    [Tooltip("Add the functions you want to happen when this button is poked!")]
    public UnityEvent onClick;

    private XRHandSubsystem handSubsystem;
    private Coroutine hoverCoroutine;
    private float calculatedExpandedWidth;
    private bool isInitialized = false;
    private bool isHovered = false;
    private float lastClickTime = 0f;

    void Start()
    {
        // Auto-find XR Origin if you forget to drag it in
        if (xrOrigin == null)
        {
            var origin = FindObjectOfType<Unity.XR.CoreUtils.XROrigin>();
            if (origin != null) xrOrigin = origin.transform;
        }

        if (labelText != null) 
        {
            labelText.ForceMeshUpdate(); 
            calculatedExpandedWidth = collapsedWidth + labelText.preferredWidth + padding + stretchOffset;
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
            isHovered = false;
        }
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

    void Update()
    {
        // Find the Hand Subsystem
        if (handSubsystem == null)
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            if (subsystems.Count > 0) handSubsystem = subsystems[0];
            return;
        }

        bool isHoveringNow = false;
        bool isPokingNow = false;

        // Check both hands simultaneously
        CheckHand(handSubsystem.leftHand, ref isHoveringNow, ref isPokingNow);
        CheckHand(handSubsystem.rightHand, ref isHoveringNow, ref isPokingNow);

        // --- Handle Hover State Changes ---
        if (isHoveringNow && !isHovered)
        {
            isHovered = true;
            if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
            hoverCoroutine = StartCoroutine(AnimateButton(calculatedExpandedWidth, 1f));
        }
        else if (!isHoveringNow && isHovered)
        {
            isHovered = false;
            if (hoverCoroutine != null) StopCoroutine(hoverCoroutine);
            hoverCoroutine = StartCoroutine(AnimateButton(collapsedWidth, 0f));
        }

        // --- Handle Poke Event ---
        if (isPokingNow && Time.time >= lastClickTime + clickCooldown)
        {
            lastClickTime = Time.time;
            onClick?.Invoke();
        }
    }

    private void CheckHand(XRHand hand, ref bool isHoveringNow, ref bool isPokingNow)
    {
        if (!hand.isTracked) return;

        // Isolate the physical Index Tip joint
        var indexTip = hand.GetJoint(XRHandJointID.IndexTip);
        if (indexTip.TryGetPose(out Pose indexPose))
        {
            // Convert local tracking pose to true world space
            Vector3 worldIndexPos = xrOrigin != null ? xrOrigin.TransformPoint(indexPose.position) : indexPose.position;
            Vector3 buttonToFinger = worldIndexPos - transform.position;
            
            // In Unity UI, standard Canvas surfaces face their local -Z direction towards the user
            Vector3 canvasForward = -transform.forward; 

            // Calculate radial distance (flat along the canvas) and depth (perpendicular)
            Vector3 planarVector = Vector3.ProjectOnPlane(buttonToFinger, canvasForward);
            float planeDistance = planarVector.magnitude;
            float distanceInFront = Vector3.Dot(buttonToFinger, canvasForward);

            if (planeDistance <= hoverRadius)
            {
                // Hover occurs between 5cm in front of the button down to 5cm behind it
                if (distanceInFront <= hoverDistance && distanceInFront >= -0.05f) 
                {
                    isHoveringNow = true;

                    // Poke occurs if the finger pushes deeper into the button than the threshold (negative front distance)
                    if (distanceInFront <= -pokeDepth) 
                    {
                        isPokingNow = true;
                    }
                }
            }
        }
    }

    private IEnumerator AnimateButton(float targetWidth, float targetAlpha) 
    {
        float startWidth = buttonBackground.sizeDelta.x;
        float startAlpha = labelText.color.a;
        float time = 0f;

        while (time < animSpeed) 
        {
            time += Time.deltaTime;
            // SmoothStep creates a slight ease-in/ease-out bounce
            float t = Mathf.SmoothStep(0f, 1f, time / animSpeed); 
            
            buttonBackground.sizeDelta = new Vector2(Mathf.Lerp(startWidth, targetWidth, t), buttonBackground.sizeDelta.y);
            
            Color c = labelText.color;
            c.a = Mathf.Lerp(startAlpha, targetAlpha, t);
            labelText.color = c;

            yield return null;
        }
        
        buttonBackground.sizeDelta = new Vector2(targetWidth, buttonBackground.sizeDelta.y);
        Color finalC = labelText.color;
        finalC.a = targetAlpha;
        labelText.color = finalC;
    }
}