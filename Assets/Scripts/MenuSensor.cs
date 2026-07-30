using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class MenuSensor : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Drag the Menu_Canvas here")]
    public GameObject menuCanvas; 
    [Tooltip("Drag your Main Camera here")]
    public Transform playerCamera;
    [Tooltip("Drag your XR Origin here")]
    public Transform xrOrigin;
    [Tooltip("Drag the Menu_Canvas here so we can talk to the BodyLockedUI script")]
    public BodyLockedUI bodyLockedUI;

    [Header("Hand Tracking")]
    [Tooltip("Which hand triggers the menu?")]
    public Handedness handedness = Handedness.Right;

    [Header("Swipe Thresholds")]
    [Tooltip("How fast to swipe down to open (negative number)")]
    public float swipeDownThreshold = -1.5f; 
    [Tooltip("How fast to swipe left to close (negative number)")]
    public float swipeLeftThreshold = -1.5f; 

    public float cooldownTime = 1.0f;

    [Tooltip("Drag Menu_Background panel here")]
    public UIAnimation uiAnimator;

    private XRHandSubsystem handSubsystem;
    private Vector3 previousMidpoint;
    private float cooldownTimer = 0f;
    private bool isMenuOpen = false;
    private bool wasTrackedLastFrame = false;

    void Start()
    {
        if (menuCanvas != null)
        {
            menuCanvas.SetActive(false);
        }
    }

    void Update()
    {
        if (cooldownTimer > 0) cooldownTimer -= Time.deltaTime;

        // Spacebar debug for the editor (Mouse Position)
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && cooldownTimer <= 0)
        {
            if (isMenuOpen) 
            {
                CloseMenu();
            }
            else 
            {
                // Find where the mouse is in the 3D world, 0.5 meters in front of the camera
                Vector3 mouseWorldPos = GetMouseWorldPosition();
                OpenMenu(mouseWorldPos);
            }
            cooldownTimer = cooldownTime;
        }

        // Find the XR Hand Subsystem if don't have it yet
        if (handSubsystem == null)
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            if (subsystems.Count > 0) handSubsystem = subsystems[0];
            return; 
        }

        // Get the chosen hand data
        XRHand hand = handedness == Handedness.Right ? handSubsystem.rightHand : handSubsystem.leftHand;

        if (hand.isTracked)
        {
            var indexTip = hand.GetJoint(XRHandJointID.IndexTip);
            var middleTip = hand.GetJoint(XRHandJointID.MiddleTip);

            if (indexTip.TryGetPose(out Pose indexPose) && middleTip.TryGetPose(out Pose middlePose))
            {
                // Find midpoint in raw tracking space
                Vector3 trackingMidpoint = (indexPose.position + middlePose.position) / 2f;
                
                // Convert to true world space using the XR Origin's transform
                Vector3 worldMidpoint = xrOrigin.TransformPoint(trackingMidpoint);
                Vector3 indexWorldPos = xrOrigin.TransformPoint(indexPose.position); // True index tip position

                if (wasTrackedLastFrame && cooldownTimer <= 0)
                {
                    // Calculate World Velocity
                    Vector3 velocityWorld = (worldMidpoint - previousMidpoint) / Time.deltaTime;
                    
                    // Convert to Local Velocity relative to the player's vision
                    Vector3 velocityLocal = playerCamera.InverseTransformDirection(velocityWorld);

                    // VR Hand Trigger (Index Finger Position)
                    if (!isMenuOpen && velocityLocal.y < swipeDownThreshold)
                    {
                        OpenMenu(indexWorldPos); // Pass the index finger tip!
                        cooldownTimer = cooldownTime;
                    }
                    else if (isMenuOpen && velocityLocal.x < swipeLeftThreshold)
                    {
                        CloseMenu();
                        cooldownTimer = cooldownTime;
                    }
                }

                previousMidpoint = worldMidpoint;
                wasTrackedLastFrame = true;
            }
        }
        else
        {
            wasTrackedLastFrame = false;
        }
    }

    // Pass the calculated spawn location into this method
    private void OpenMenu(Vector3 spawnLocation)
    {
        isMenuOpen = true;
        if (menuCanvas != null) 
        {
            menuCanvas.SetActive(true);
            
            // Tell the UI exactly where to lock itself!
            if (bodyLockedUI != null)
            {
                bodyLockedUI.SetSpawnPosition(spawnLocation);
            }

            // Trigger the cascading animation
            if (uiAnimator != null)
            {
                uiAnimator.PlayOpenAnimation();
            }
        }
    }

    private void CloseMenu()
    {
        isMenuOpen = false;
        
        if (uiAnimator != null)
        {
            uiAnimator.PlayCloseAnimation(() => 
            {
                if (menuCanvas != null) menuCanvas.SetActive(false);
            });
        }
        else
        {
            if (menuCanvas != null) menuCanvas.SetActive(false);
        }
    }

    // Convert mouse cursor to 3D world space
    private Vector3 GetMouseWorldPosition()
    {
        if (Mouse.current != null && playerCamera != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            // Project the cursor 0.5 units away from the camera screen
            Vector3 screenPoint = new Vector3(mousePos.x, mousePos.y, 0.5f); 
            
            Camera cam = playerCamera.GetComponent<Camera>();
            if (cam != null)
            {
                return cam.ScreenToWorldPoint(screenPoint);
            }
        }
        
        // Fallback just in case
        return playerCamera != null ? playerCamera.position + playerCamera.forward * 0.5f : Vector3.zero;
    }
}