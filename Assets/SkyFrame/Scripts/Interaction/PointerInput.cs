using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Hands;

namespace SkyFrame.Interaction
{
    /// <summary>
    /// Drives <see cref="SpatialButton"/>s from three sources:
    /// 1. Tracked hands (XR Hands): poke a button with an index fingertip.
    /// 2. XR controllers (Input System): point the ray and pull the trigger.
    /// 3. Mouse (Editor / desktop testing): click.
    /// </summary>
    public class PointerInput : MonoBehaviour
    {
        const float PokeRadius = 0.012f;
        const float RayLength = 5f;

        readonly List<XRHandSubsystem> _handSubsystems = new List<XRHandSubsystem>();
        readonly Collider[] _overlap = new Collider[8];
        readonly HashSet<SpatialButton> _touching = new HashSet<SpatialButton>();
        readonly HashSet<SpatialButton> _touchingNow = new HashSet<SpatialButton>();

        InputAction _rightPos, _rightRot, _rightTrigger, _leftPos, _leftRot, _leftTrigger;
        Camera _camera;
        LineRenderer _ray;

        void OnEnable()
        {
            _rightPos = new InputAction("rightPos", InputActionType.Value, "<XRController>{RightHand}/devicePosition");
            _rightRot = new InputAction("rightRot", InputActionType.Value, "<XRController>{RightHand}/deviceRotation");
            _rightTrigger = new InputAction("rightTrigger", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
            _leftPos = new InputAction("leftPos", InputActionType.Value, "<XRController>{LeftHand}/devicePosition");
            _leftRot = new InputAction("leftRot", InputActionType.Value, "<XRController>{LeftHand}/deviceRotation");
            _leftTrigger = new InputAction("leftTrigger", InputActionType.Button, "<XRController>{LeftHand}/{TriggerButton}");
            foreach (var a in All()) a.Enable();
        }

        void OnDisable()
        {
            foreach (var a in All()) { a.Disable(); a.Dispose(); }
        }

        IEnumerable<InputAction> All()
        {
            yield return _rightPos; yield return _rightRot; yield return _rightTrigger;
            yield return _leftPos; yield return _leftRot; yield return _leftTrigger;
        }

        public void Init(Material rayMaterial)
        {
            var go = new GameObject("ControllerRay");
            go.transform.SetParent(transform, false);
            _ray = go.AddComponent<LineRenderer>();
            _ray.sharedMaterial = rayMaterial;
            _ray.widthMultiplier = 0.003f;
            _ray.positionCount = 2;
            _ray.enabled = false;
        }

        void Update()
        {
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;

            UpdateHands();
            bool rayShown = UpdateController(_rightPos, _rightRot, _rightTrigger);
            if (!rayShown) rayShown = UpdateController(_leftPos, _leftRot, _leftTrigger);
            if (_ray != null) _ray.enabled = rayShown;
            UpdateMouse();
        }

        /// <summary>Tracking space = parent of the camera (the XR Origin's Camera Offset).</summary>
        Transform TrackingSpace => _camera.transform.parent != null ? _camera.transform.parent : _camera.transform;

        void UpdateHands()
        {
            _touchingNow.Clear();
            SubsystemManager.GetSubsystems(_handSubsystems);
            foreach (var subsystem in _handSubsystems)
            {
                if (!subsystem.running) continue;
                PokeWith(subsystem.leftHand);
                PokeWith(subsystem.rightHand);
            }

            // A press fires when a fingertip enters a button, not while it stays inside.
            foreach (var b in _touchingNow)
            {
                if (!_touching.Contains(b)) b.Press();
                b.SetHover();
            }
            _touching.Clear();
            _touching.UnionWith(_touchingNow);
        }

        void PokeWith(XRHand hand)
        {
            if (!hand.isTracked) return;
            if (!hand.GetJoint(XRHandJointID.IndexTip).TryGetPose(out Pose pose)) return;
            Vector3 tip = TrackingSpace.TransformPoint(pose.position);
            int n = Physics.OverlapSphereNonAlloc(tip, PokeRadius, _overlap, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                var b = _overlap[i].GetComponent<SpatialButton>();
                if (b != null) _touchingNow.Add(b);
            }
        }

        bool UpdateController(InputAction pos, InputAction rot, InputAction trigger)
        {
            // No controller bound (hands-only session): skip the ray.
            if (pos.controls.Count == 0 || rot.controls.Count == 0) return false;
            Vector3 origin = TrackingSpace.TransformPoint(pos.ReadValue<Vector3>());
            Quaternion rotation = TrackingSpace.rotation * rot.ReadValue<Quaternion>();
            Vector3 dir = rotation * Vector3.forward;
            Vector3 end = origin + dir * RayLength;

            if (Physics.Raycast(origin, dir, out RaycastHit hit, RayLength, ~0, QueryTriggerInteraction.Collide))
            {
                end = hit.point;
                var b = hit.collider.GetComponent<SpatialButton>();
                if (b != null)
                {
                    b.SetHover();
                    if (trigger.WasPressedThisFrame()) b.Press();
                }
            }

            if (_ray != null)
            {
                _ray.SetPosition(0, origin);
                _ray.SetPosition(1, end);
            }
            return true;
        }

        void UpdateMouse()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            Ray r = _camera.ScreenPointToRay(mouse.position.ReadValue());
            if (!Physics.Raycast(r, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Collide)) return;
            var b = hit.collider.GetComponent<SpatialButton>();
            if (b == null) return;
            b.SetHover();
            if (mouse.leftButton.wasPressedThisFrame) b.Press();
        }
    }
}
