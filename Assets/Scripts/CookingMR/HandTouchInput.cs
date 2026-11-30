using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

namespace CookingMR
{
    // Reads XR Hands joints once per frame and:
    //  - presses TouchButton3D when an index fingertip touches it ("Hand Touch")
    //  - exposes palm poses for gestures (palm-up Spawn Menu)
    //  - editor fallback: left mouse click on a button
    public class HandTouchInput : MonoBehaviour
    {
        public static HandTouchInput Instance { get; private set; }

        [Tooltip("Hand joints are relative to this (OVRCameraRig/TrackingSpace). Auto-found if empty.")]
        public Transform trackingSpace;
        [Tooltip("Fingertip touch radius in meters")]
        public float tipRadius = 0.012f;
        [Tooltip("Once a button is touched, the fingertip must move this much further away before it counts as released. Stops jitter from pressing the same button again.")]
        public float releaseMargin = 0.015f;
        public bool mouseFallback = true;

        public bool LeftTracked { get; private set; }
        public bool RightTracked { get; private set; }

        XRHandSubsystem subsystem;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();
        readonly List<Vector3> tips = new List<Vector3>(2);
        Pose leftPalm, rightPalm;
        readonly List<Vector3> leftPoints = new List<Vector3>(8), rightPoints = new List<Vector3>(8);
        static readonly XRHandJointID[] s_SafetyJoints =
        {
            XRHandJointID.ThumbTip, XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip,
            XRHandJointID.IndexIntermediate, XRHandJointID.MiddleIntermediate, XRHandJointID.Palm,
        };
        bool leftPalmOk, rightPalmOk;

        void Awake()
        {
            Instance = this;
            if (trackingSpace == null)
            {
                var sensor = FindFirstObjectByType<MenuSensor>();
                if (sensor != null && sensor.xrOrigin != null) trackingSpace = sensor.xrOrigin;
                if (trackingSpace == null) { var ts = GameObject.Find("TrackingSpace"); if (ts != null) trackingSpace = ts.transform; }
            }
        }

        void Update()
        {
            AcquireSubsystem();
            tips.Clear();
            leftPalmOk = rightPalmOk = false;
            leftPoints.Clear(); rightPoints.Clear();
            LeftTracked = RightTracked = false;

            if (subsystem != null)
            {
                ReadHand(subsystem.leftHand, true);
                ReadHand(subsystem.rightHand, false);
            }

            // Fingertip touch
            var buttons = TouchButton3D.All.ToArray();
            foreach (var b in buttons)
            {
                if (b == null || b.Collider == null || !b.isActiveAndEnabled) continue;
                bool touching = false;
                float r = b.IsTouching ? tipRadius + releaseMargin : tipRadius; // harder to leave than to enter
                foreach (var p in tips)
                {
                    Vector3 cp = b.Collider.ClosestPoint(p);
                    if ((cp - p).sqrMagnitude <= r * r) { touching = true; break; }
                }
                b.SetTouching(touching);
            }

            // Editor / simulator mouse fallback
            if (mouseFallback && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Camera.main != null)
            {
                Ray ray = Camera.main.ScreenPointToRay(Mouse.current.position.ReadValue());
                var hits = Physics.RaycastAll(ray, 10f, ~0, QueryTriggerInteraction.Collide);
                System.Array.Sort(hits, (a, c) => a.distance.CompareTo(c.distance));
                foreach (var h in hits)
                {
                    var btn = h.collider.GetComponent<TouchButton3D>();
                    if (btn != null && btn.isActiveAndEnabled) { btn.Press(); break; }
                }
            }
        }

        void AcquireSubsystem()
        {
            if (subsystem != null && subsystem.running) return;
            subsystem = null;
            SubsystemManager.GetSubsystems(s_Subsystems);
            foreach (var s in s_Subsystems) if (s.running) { subsystem = s; break; }
        }

        void ReadHand(XRHand hand, bool left)
        {
            if (!hand.isTracked) return;
            if (left) LeftTracked = true; else RightTracked = true;

            if (hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose tip)) tips.Add(ToWorld(tip).position);
            var pts = left ? leftPoints : rightPoints;
            foreach (var j in s_SafetyJoints)
                if (hand.GetJoint(j).TryGetPose(out Pose jp)) pts.Add(ToWorld(jp).position);
            if (hand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose palm))
            {
                if (left) { leftPalm = ToWorld(palm); leftPalmOk = true; }
                else { rightPalm = ToWorld(palm); rightPalmOk = true; }
            }
        }

        Pose ToWorld(Pose p)
        {
            if (trackingSpace == null) return p;
            return new Pose(trackingSpace.TransformPoint(p.position), trackingSpace.rotation * p.rotation);
        }

        // Fingertips + palm of one hand in world space (used for knife safety). Empty when the hand isn't tracked.
        public IReadOnlyList<Vector3> HandPoints(bool left) => left ? leftPoints : rightPoints;

        public bool TryGetPalm(bool left, out Pose pose)
        {
            pose = left ? leftPalm : rightPalm;
            return left ? leftPalmOk : rightPalmOk;
        }
    }
}
