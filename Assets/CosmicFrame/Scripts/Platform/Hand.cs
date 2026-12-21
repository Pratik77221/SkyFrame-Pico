using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace CosmicFrame
{
    /// <summary>Hand joints used by SkyFrame (named as in the Quest version, which used Meta's Interaction SDK).</summary>
    public enum HandJointId
    {
        HandWristRoot,
        HandThumbTip,
        HandIndex1,
        HandIndexTip,
        HandMiddle1,
        HandRing1,
    }

    /// <summary>
    /// One tracked hand on PICO, read from Unity's XR Hands (the PICO SDK provides the hand subsystem).
    /// Keeps the small API the Quest version used (IsConnected, GetJointPose, pinch), so placement,
    /// map scaling, panel grabbing and map touch work unchanged. Joint poses are returned in world space.
    /// </summary>
    public class Hand : MonoBehaviour
    {
        public Handedness handedness = Handedness.Left;

        [Tooltip("Thumb and index tips closer than this start a pinch, in metres.")]
        public float pinchOn = 0.018f;
        [Tooltip("A pinch ends when the tips are further apart than this, in metres.")]
        public float pinchOff = 0.03f;

        static readonly List<XRHandSubsystem> Subsystems = new List<XRHandSubsystem>();
        static XRHandSubsystem _subsystem;
        static int _lookupFrame = -1;

        bool _pinching;
        int _pinchFrame = -1;

        public static XRHandSubsystem Subsystem
        {
            get
            {
                if (_lookupFrame == Time.frameCount) return _subsystem;
                _lookupFrame = Time.frameCount;
                if (_subsystem != null && _subsystem.running) return _subsystem;
                _subsystem = null;
                SubsystemManager.GetSubsystems(Subsystems);
                foreach (var s in Subsystems)
                    if (s.running) { _subsystem = s; break; }
                return _subsystem;
            }
        }

        XRHand Data
        {
            get
            {
                var s = Subsystem;
                if (s == null) return default;
                return handedness == Handedness.Left ? s.leftHand : s.rightHand;
            }
        }

        /// <summary>A hand subsystem is running and this hand is currently tracked.</summary>
        public bool IsConnected => Subsystem != null && Data.isTracked;

        /// <summary>Tracking data for this frame is usable.</summary>
        public bool IsTrackedDataValid => IsConnected;

        /// <summary>XR Hands has no separate confidence flag; a tracked hand counts as confident.</summary>
        public bool IsHighConfidence => IsConnected;

        /// <summary>World-space pose of a joint.</summary>
        public bool GetJointPose(HandJointId id, out Pose pose)
        {
            pose = default;
            if (!IsConnected) return false;
            if (!Data.GetJoint(Map(id)).TryGetPose(out Pose local)) return false;
            Transform space = TrackingSpace;
            pose = space != null
                ? new Pose(space.TransformPoint(local.position), space.rotation * local.rotation)
                : local;
            return true;
        }

        /// <summary>Thumb and index tips touching, with a little hysteresis so a pinch does not flicker.</summary>
        public bool GetIndexFingerIsPinching()
        {
            if (_pinchFrame == Time.frameCount) return _pinching;
            _pinchFrame = Time.frameCount;
            if (!GetJointPose(HandJointId.HandThumbTip, out Pose thumb) || !GetJointPose(HandJointId.HandIndexTip, out Pose index))
            {
                _pinching = false;
                return false;
            }
            float d = Vector3.Distance(thumb.position, index.position);
            _pinching = _pinching ? d < pinchOff : d < pinchOn;
            return _pinching;
        }

        /// <summary>Hand joints are reported relative to the XR Origin's camera offset (the camera's parent).</summary>
        public static Transform TrackingSpace
        {
            get
            {
                var cam = Camera.main;
                if (cam == null) return null;
                return cam.transform.parent != null ? cam.transform.parent : cam.transform;
            }
        }

        static XRHandJointID Map(HandJointId id)
        {
            switch (id)
            {
                case HandJointId.HandWristRoot: return XRHandJointID.Wrist;
                case HandJointId.HandThumbTip: return XRHandJointID.ThumbTip;
                case HandJointId.HandIndex1: return XRHandJointID.IndexProximal;
                case HandJointId.HandIndexTip: return XRHandJointID.IndexTip;
                case HandJointId.HandMiddle1: return XRHandJointID.MiddleProximal;
                case HandJointId.HandRing1: return XRHandJointID.RingProximal;
                default: return XRHandJointID.Wrist;
            }
        }
    }

    /// <summary>A point on the map surface (replaces Meta's SurfaceHit).</summary>
    public struct SurfaceHit
    {
        public Vector3 Point;
        public Vector3 Normal;
        public float Distance;
    }
}
