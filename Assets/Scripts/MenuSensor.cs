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

    [Header("Gesture Thresholds (meters)")]
    public float extendedFingerMinDistance = 0.075f;
    public float curledFingerMaxDistance = 0.06f;

    private XRHandSubsystem handSubsystem;
    private static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();

    private Vector3 previousWristPosLeft;
    private Vector3 previousWristPosRight;
    private bool wasTrackedLastFrameLeft = false;
    private bool wasTrackedLastFrameRight = false;

    private float cooldownTimer = 0f;
    private bool isMenuOpen = false;

    void OnDisable()
    {
        // FIX: clear the reference so Update() subscribes again after re-enable.
        if (handSubsystem != null) handSubsystem.updatedHands -= OnUpdatedHands;
        handSubsystem = null;
        wasTrackedLastFrameLeft = false;
        wasTrackedLastFrameRight = false;
    }

    void Start()
    {
        if (menuCanvas != null) menuCanvas.SetActive(false);
    }

    void Update()
    {
        if (cooldownTimer > 0) cooldownTimer -= Time.deltaTime;

        var kb = DebugShortcuts.Keyboard; // null while keyboard shortcuts are switched off in the Debug Panel
        bool keyboardToggle = kb != null && kb.bKey.wasPressedThisFrame;

        if ((debugToggleMenu != lastDebugToggleState || keyboardToggle) && cooldownTimer <= 0)
        {
            if (isMenuOpen) CloseMenu(Vector2.left);
            else OpenMenu(playerCamera != null ? playerCamera.position + playerCamera.forward * 0.5f : Vector3.zero);

            if (keyboardToggle) debugToggleMenu = isMenuOpen;
            lastDebugToggleState = debugToggleMenu;
            cooldownTimer = cooldownTime;
        }

        // FIX: only pick a RUNNING subsystem, and re-acquire if it stopped.
        if (handSubsystem == null || !handSubsystem.running)
        {
            if (handSubsystem != null) handSubsystem.updatedHands -= OnUpdatedHands;
            handSubsystem = null;

            SubsystemManager.GetSubsystems(s_Subsystems);
            foreach (var s in s_Subsystems)
            {
                if (s.running)
                {
                    handSubsystem = s;
                    handSubsystem.updatedHands += OnUpdatedHands;
                    break;
                }
            }
        }
    }

    private void OnUpdatedHands(XRHandSubsystem subsystem, XRHandSubsystem.UpdateSuccessFlags updateSuccessFlags, XRHandSubsystem.UpdateType updateType)
    {
        if (updateType != XRHandSubsystem.UpdateType.Dynamic) return;
        if (xrOrigin == null || playerCamera == null) return; // FIX: avoid null errors

        ProcessHandSwipe(subsystem.leftHand, ref previousWristPosLeft, ref wasTrackedLastFrameLeft);
        ProcessHandSwipe(subsystem.rightHand, ref previousWristPosRight, ref wasTrackedLastFrameRight);
    }

    private void ProcessHandSwipe(XRHand hand, ref Vector3 previousWristPos, ref bool wasTrackedLastFrame)
    {
        if (!hand.isTracked)
        {
            wasTrackedLastFrame = false;
            return;
        }

        bool isLeftHand = hand.handedness == Handedness.Left;
        bool keyboardSalute = false;
        var kb = DebugShortcuts.Keyboard;
        if (kb != null)
            keyboardSalute = isLeftHand ? kb.zKey.isPressed : kb.xKey.isPressed;

        bool isHoldingSalute = debugForceSalute || IsTwoFingerSalute(hand) || keyboardSalute;

        var wristJoint = hand.GetJoint(XRHandJointID.Wrist);
        var palmJoint = hand.GetJoint(XRHandJointID.Palm);

        if (wristJoint.TryGetPose(out Pose wristPose) && palmJoint.TryGetPose(out Pose palmPose))
        {
            Vector3 worldWristPos = xrOrigin.TransformPoint(wristPose.position);
            Vector3 spawnWorldPos = xrOrigin.TransformPoint(palmPose.position);

            // FIX: the fingertip is what pokes the menu, so test IT (not the palm) against the menu.
            Vector3 tipWorldPos = spawnWorldPos;
            if (hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tipPose))
                tipWorldPos = xrOrigin.TransformPoint(tipPose.position);
            bool handNearMenu = IsNearMenu(tipWorldPos) || IsNearMenu(spawnWorldPos);
            if (isMenuOpen && handNearMenu) MenuInteraction.HandNear(); // keeps the menu from moving while you reach for it

            float dt = Time.deltaTime;
            if (wasTrackedLastFrame && cooldownTimer <= 0 && dt > 0f)
            {
                Vector3 velocityWorld = (worldWristPos - previousWristPos) / dt;

                // FIX: measure the swipe relative to the direction the player FACES (yaw only).
                // Using the full head rotation meant looking down at the counter changed what "down" means.
                Vector3 flatForward = Vector3.ProjectOnPlane(playerCamera.forward, Vector3.up);
                if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.ProjectOnPlane(playerCamera.up, Vector3.up);
                Quaternion yawRotation = Quaternion.LookRotation(flatForward.normalized, Vector3.up);
                Vector3 velocityLocal = Quaternion.Inverse(yawRotation) * velocityWorld;

                Vector2 swipe2D = new Vector2(velocityLocal.x, velocityLocal.y);

                if (!isMenuOpen && isHoldingSalute && velocityLocal.y < swipeDownThreshold)
                {
                    OpenMenu(spawnWorldPos);
                    debugToggleMenu = true;
                    lastDebugToggleState = true;
                    cooldownTimer = cooldownTime;
                }
                else if (isMenuOpen && isHoldingSalute && swipe2D.magnitude > closeSpeedThreshold
                         && !MenuInteraction.IsBusy(1f) && !handNearMenu) // FIX: pressing a button fast no longer closes the menu
                {
                    CloseMenu(swipe2D.normalized);
                    debugToggleMenu = false;
                    lastDebugToggleState = false;
                    cooldownTimer = cooldownTime;
                }
            }

            previousWristPos = worldWristPos;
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

        // FIX: if ANY joint is missing, the gesture is not recognized
        // (previously a missing joint returned 0 and counted as a curled finger).
        if (!TryGetDistanceToPalm(hand, XRHandJointID.IndexTip, palmPose.position, out float indexDist)) return false;
        if (!TryGetDistanceToPalm(hand, XRHandJointID.MiddleTip, palmPose.position, out float middleDist)) return false;
        if (!TryGetDistanceToPalm(hand, XRHandJointID.RingTip, palmPose.position, out float ringDist)) return false;
        if (!TryGetDistanceToPalm(hand, XRHandJointID.LittleTip, palmPose.position, out float pinkyDist)) return false;

        return indexDist > extendedFingerMinDistance && middleDist > extendedFingerMinDistance
            && ringDist < curledFingerMaxDistance && pinkyDist < curledFingerMaxDistance;
    }

    private bool TryGetDistanceToPalm(XRHand hand, XRHandJointID jointID, Vector3 palmPosition, out float distance)
    {
        if (hand.GetJoint(jointID).TryGetPose(out Pose jointPose))
        {
            distance = Vector3.Distance(jointPose.position, palmPosition);
            return true;
        }
        distance = float.MaxValue;
        return false;
    }

    [Tooltip("A hand closer than this to the menu (meters) can't swipe it closed, so fast pokes don't close it")]
    public float noCloseNearMenuDistance = 0.25f;

    private bool IsNearMenu(Vector3 handWorldPos)
    {
        if (menuCanvas == null || !menuCanvas.activeInHierarchy) return false;
        return Vector3.Distance(handWorldPos, menuCanvas.transform.position) < noCloseNearMenuDistance + 0.4f
            && Mathf.Abs(Vector3.Dot(handWorldPos - menuCanvas.transform.position, menuCanvas.transform.forward)) < noCloseNearMenuDistance;
    }

    // DEBUG: open/close the menu 0.5 m in front of the camera (used by the Debug Panel)
    public void DebugToggleMenu()
    {
        if (isMenuOpen) CloseMenu(Vector2.left);
        else OpenMenu(playerCamera != null ? playerCamera.position + playerCamera.forward * 0.5f : Vector3.zero);
        debugToggleMenu = isMenuOpen;
        lastDebugToggleState = debugToggleMenu;
        cooldownTimer = 0f;
    }

    // Called by CookingMR.MissionManager when a mission starts
    public bool IsMenuOpen => isMenuOpen;

    public void CloseMenuFromCode()
    {
        if (!isMenuOpen) return;
        CloseMenu(Vector2.down);
        debugToggleMenu = false;
        lastDebugToggleState = false;
        cooldownTimer = cooldownTime;
    }

    private void OpenMenu(Vector3 spawnLocation)
    {
        isMenuOpen = true;
        if (menuCanvas != null)
        {
            menuCanvas.transform.position = spawnLocation;
            menuCanvas.SetActive(true);

            if (bodyLockedUI != null) bodyLockedUI.SetSpawnPosition(spawnLocation);
            if (uiAnimator != null) uiAnimator.PlayOpenAnimation();
        }
    }

    private void CloseMenu(Vector2 swipeDirection)
    {
        isMenuOpen = false;

        if (uiAnimator != null && uiAnimator.isActiveAndEnabled)
        {
            uiAnimator.PlayCloseAnimation(swipeDirection, () =>
            {
                if (menuCanvas != null && !isMenuOpen) menuCanvas.SetActive(false);
            });
        }
        else
        {
            if (menuCanvas != null) menuCanvas.SetActive(false);
        }
    }
}
