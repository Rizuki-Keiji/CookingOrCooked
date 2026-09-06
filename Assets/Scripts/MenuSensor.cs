using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.InputSystem;
using System.Collections.Generic;

public class MenuSensor : MonoBehaviour
{
    [Header("References")]
    public GameObject menuCanvas; 
    public Transform playerCamera;
    public Transform xrOrigin;
    public BodyLockedUI bodyLockedUI;
    
    [Header("Debug")]
    public bool debugForceSalute = false;
    public bool debugToggleMenu = false;
    private bool lastDebugToggleState = false;
    
    [Header("Swipe Settings")]
    [Tooltip("How fast to swipe down to open (negative number)")]
    public float swipeDownThreshold = -1.5f; 
    [Tooltip("How fast you must swipe in ANY direction to close (positive speed)")]
    public float closeSpeedThreshold = 1.5f; 

    public float cooldownTime = 1.0f;
    public UIAnimation uiAnimator;

    private XRHandSubsystem handSubsystem;
    
    private Vector3 previousWristPosLeft;
    private Quaternion previousWristRotLeft;
    private Vector3 previousWristPosRight;
    private Quaternion previousWristRotRight;
    private bool wasTrackedLastFrameLeft = false;
    private bool wasTrackedLastFrameRight = false;

    private float cooldownTimer = 0f;
    private bool isMenuOpen = false;

    void OnDisable()
    {
        if (handSubsystem != null) handSubsystem.updatedHands -= OnUpdatedHands;
    }

    void Start()
    {
        if (menuCanvas != null) menuCanvas.SetActive(false);
    }

    void Update()
    {
        if (cooldownTimer > 0) cooldownTimer -= Time.deltaTime;

        bool keyboardToggle = Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame;

        if ((debugToggleMenu != lastDebugToggleState || keyboardToggle) && cooldownTimer <= 0)
        {
            if (isMenuOpen) CloseMenu(Vector2.left); // Default debug close left
            else OpenMenu(playerCamera != null ? playerCamera.position + playerCamera.forward * 0.5f : Vector3.zero);
            
            lastDebugToggleState = debugToggleMenu;
            if (keyboardToggle) debugToggleMenu = isMenuOpen;
            cooldownTimer = cooldownTime;
        }

        if (handSubsystem == null)
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            if (subsystems.Count > 0) 
            {
                handSubsystem = subsystems[0];
                handSubsystem.updatedHands += OnUpdatedHands; 
            }
        }
    }

    private void OnUpdatedHands(XRHandSubsystem subsystem, XRHandSubsystem.UpdateSuccessFlags updateSuccessFlags, XRHandSubsystem.UpdateType updateType)
    {
        if (updateType != XRHandSubsystem.UpdateType.Dynamic) return;

        ProcessHandSwipe(subsystem.leftHand, ref previousWristPosLeft, ref previousWristRotLeft, ref wasTrackedLastFrameLeft);
        ProcessHandSwipe(subsystem.rightHand, ref previousWristPosRight, ref previousWristRotRight, ref wasTrackedLastFrameRight);
    }

    private void ProcessHandSwipe(XRHand hand, ref Vector3 previousWristPos, ref Quaternion previousWristRot, ref bool wasTrackedLastFrame)
    {
        if (!hand.isTracked)
        {
            wasTrackedLastFrame = false;
            return;
        }

        bool isLeftHand = hand.handedness == UnityEngine.XR.Hands.Handedness.Left;
        bool keyboardSalute = false;
        if (Keyboard.current != null)
        {
            keyboardSalute = isLeftHand ? Keyboard.current.zKey.isPressed : Keyboard.current.xKey.isPressed;
        }

        bool isHoldingSalute = debugForceSalute || IsTwoFingerSalute(hand) || keyboardSalute;

        var wristJoint = hand.GetJoint(XRHandJointID.Wrist); 
        var palmJoint = hand.GetJoint(XRHandJointID.Palm); 

        if (wristJoint.TryGetPose(out Pose wristPose) && palmJoint.TryGetPose(out Pose palmPose))
        {
            Vector3 worldWristPos = xrOrigin.TransformPoint(wristPose.position);
            Quaternion worldWristRot = xrOrigin.rotation * wristPose.rotation;
            Vector3 spawnWorldPos = xrOrigin.TransformPoint(palmPose.position); 

            if (wasTrackedLastFrame && cooldownTimer <= 0)
            {
                Vector3 velocityWorld = (worldWristPos - previousWristPos) / Time.deltaTime;
                Vector3 velocityLocal = playerCamera.InverseTransformDirection(velocityWorld);
                
                // Get a flat 2D representation of the swipe velocity (X and Y only)
                Vector2 swipe2D = new Vector2(velocityLocal.x, velocityLocal.y);

                if (!isMenuOpen && isHoldingSalute && velocityLocal.y < swipeDownThreshold)
                {
                    OpenMenu(spawnWorldPos);
                    debugToggleMenu = true; 
                    lastDebugToggleState = true;
                    cooldownTimer = cooldownTime;
                }
                // Check if speed exceeds threshold in ANY direction while saluting
                else if (isMenuOpen && isHoldingSalute && swipe2D.magnitude > closeSpeedThreshold)
                {
                    // Pass the normalized direction to the close function
                    CloseMenu(swipe2D.normalized);
                    debugToggleMenu = false; 
                    lastDebugToggleState = false;
                    cooldownTimer = cooldownTime;
                }
            }

            previousWristPos = worldWristPos;
            previousWristRot = worldWristRot;
            wasTrackedLastFrame = true;
        }
        else
        {
            wasTrackedLastFrame = false;
        }
    }

    private bool IsTwoFingerSalute(XRHand hand)
    {
        if (!hand.isTracked) return false;
        if (!hand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose palmPose)) return false;

        float indexDist = GetDistanceToPalm(hand, XRHandJointID.IndexTip, palmPose.position);
        float middleDist = GetDistanceToPalm(hand, XRHandJointID.MiddleTip, palmPose.position);
        float ringDist = GetDistanceToPalm(hand, XRHandJointID.RingTip, palmPose.position);
        float pinkyDist = GetDistanceToPalm(hand, XRHandJointID.LittleTip, palmPose.position);

        return indexDist > 0.075f && middleDist > 0.075f && ringDist < 0.06f && pinkyDist < 0.06f;
    }

    private float GetDistanceToPalm(XRHand hand, XRHandJointID jointID, Vector3 palmPosition)
    {
        if (hand.GetJoint(jointID).TryGetPose(out Pose jointPose))
        {
            return Vector3.Distance(jointPose.position, palmPosition);
        }
        return 0f;
    }

    private void OpenMenu(Vector3 spawnLocation)
    {
        isMenuOpen = true;
        if (menuCanvas != null) 
        {
            // Instantly snap it to your palm so it appears exactly at the trigger location
            menuCanvas.transform.position = spawnLocation;

            menuCanvas.SetActive(true);
            
            if (bodyLockedUI != null) bodyLockedUI.SetSpawnPosition(spawnLocation);
            if (uiAnimator != null) uiAnimator.PlayOpenAnimation();
        }
    }

    // Now accepts the swipe direction!
    private void CloseMenu(Vector2 swipeDirection)
    {
        isMenuOpen = false;
        
        if (uiAnimator != null)
        {
            uiAnimator.PlayCloseAnimation(swipeDirection, () => 
            {
                if (menuCanvas != null) menuCanvas.SetActive(false);
            });
        }
        else
        {
            if (menuCanvas != null) menuCanvas.SetActive(false);
        }
    }
}