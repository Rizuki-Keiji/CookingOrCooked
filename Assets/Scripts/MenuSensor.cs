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

    [Header("Swipe & Rotate Thresholds")]
    [Tooltip("How fast to swipe down to open (negative number)")]
    public float swipeDownThreshold = -1.5f; 
    [Tooltip("How fast to swipe left to close (negative number)")]
    public float swipeLeftThreshold = -1.5f; 
    [Tooltip("How fast/far to rotate downward in degrees per second")]
    public float rotateDownThreshold = -45.0f; 

    public float cooldownTime = 1.0f;

    [Tooltip("Drag Menu_Background panel here")]
    public UIAnimation uiAnimator;

    private XRHandSubsystem handSubsystem;
    
    // Independent tracking states for both hands (Position and Rotation)
    private Vector3 previousWristPosLeft;
    private Quaternion previousWristRotLeft;
    private Vector3 previousWristPosRight;
    private Quaternion previousWristRotRight;
    private bool wasTrackedLastFrameLeft = false;
    private bool wasTrackedLastFrameRight = false;

    private float cooldownTimer = 0f;
    private bool isMenuOpen = false;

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

        // Spacebar debug for the editor
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && cooldownTimer <= 0)
        {
            if (isMenuOpen) 
            {
                CloseMenu();
            }
            else 
            {
                Vector3 mouseWorldPos = GetMouseWorldPosition();
                OpenMenu(mouseWorldPos);
            }
            cooldownTimer = cooldownTime;
        }

        // Find the XR Hand Subsystem
        if (handSubsystem == null)
        {
            var subsystems = new List<XRHandSubsystem>();
            SubsystemManager.GetSubsystems(subsystems);
            if (subsystems.Count > 0) handSubsystem = subsystems[0];
            return; 
        }

        // Process both hands independently
        ProcessHandSwipe(handSubsystem.leftHand, ref previousWristPosLeft, ref previousWristRotLeft, ref wasTrackedLastFrameLeft);
        ProcessHandSwipe(handSubsystem.rightHand, ref previousWristPosRight, ref previousWristRotRight, ref wasTrackedLastFrameRight);
    }

    private void ProcessHandSwipe(XRHand hand, ref Vector3 previousWristPos, ref Quaternion previousWristRot, ref bool wasTrackedLastFrame)
    {
        if (!hand.isTracked)
        {
            wasTrackedLastFrame = false;
            return;
        }

        var wristJoint = hand.GetJoint(XRHandJointID.Wrist); 
        var palmJoint = hand.GetJoint(XRHandJointID.Palm); 

        if (wristJoint.TryGetPose(out Pose wristPose) && palmJoint.TryGetPose(out Pose palmPose))
        {
            Vector3 worldWristPos = xrOrigin.TransformPoint(wristPose.position);
            Quaternion worldWristRot = xrOrigin.rotation * wristPose.rotation;
            Vector3 spawnWorldPos = xrOrigin.TransformPoint(palmPose.position); 

            if (wasTrackedLastFrame && cooldownTimer <= 0)
            {
                // Calculate Positional Velocity (World -> Local Head Space)
                Vector3 velocityWorld = (worldWristPos - previousWristPos) / Time.deltaTime;
                Vector3 velocityLocal = playerCamera.InverseTransformDirection(velocityWorld);

                // Calculate Rotational Velocity (Pitch / X-axis tilt delta over time)
                Quaternion rotDelta = worldWristRot * Quaternion.Inverse(previousWristRot);
                rotDelta.ToAngleAxis(out float angleInDegrees, out Vector3 axisInWorld);
                
                Vector3 axisLocal = playerCamera.InverseTransformDirection(axisInWorld);
                float pitchSpeed = (angleInDegrees / Time.deltaTime);
                if (axisLocal.x < 0) pitchSpeed *= -1f; 

                // Swipe Down + Rotate Down to Open (Requires both position and rotation)
                if (!isMenuOpen && velocityLocal.y < swipeDownThreshold && pitchSpeed < rotateDownThreshold)
                {
                    OpenMenu(spawnWorldPos);
                    cooldownTimer = cooldownTime;
                }
                // Swipe Left to Close (Position only, ignores hand rotation)
                else if (isMenuOpen && velocityLocal.x < swipeLeftThreshold)
                {
                    CloseMenu();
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

    private void OpenMenu(Vector3 spawnLocation)
    {
        isMenuOpen = true;
        if (menuCanvas != null) 
        {
            menuCanvas.SetActive(true);
            
            if (bodyLockedUI != null)
            {
                bodyLockedUI.SetSpawnPosition(spawnLocation);
            }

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

    private Vector3 GetMouseWorldPosition()
    {
        if (Mouse.current != null && playerCamera != null)
        {
            Vector2 mousePos = Mouse.current.position.ReadValue();
            Vector3 screenPoint = new Vector3(mousePos.x, mousePos.y, 0.5f); 
            
            Camera cam = playerCamera.GetComponent<Camera>();
            if (cam != null)
            {
                return cam.ScreenToWorldPoint(screenPoint);
            }
        }
        
        return playerCamera != null ? playerCamera.position + playerCamera.forward * 0.5f : Vector3.zero;
    }
}