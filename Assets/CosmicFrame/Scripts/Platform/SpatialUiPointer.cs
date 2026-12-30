using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CosmicFrame
{
    /// <summary>
    /// Lets a fingertip or a controller use the world-space uGUI panels on PICO, through XR Interaction
    /// Toolkit's XRUIInputModule (this replaces the Quest version's Meta ray and poke canvas interactions).
    ///
    /// Fingertip: the pointer looks straight at the nearest panel under the finger, so buttons highlight as
    /// the finger hovers, and a press happens when the finger touches the panel surface (released when it
    /// pulls back). Sliders and scroll views drag with the finger like any uGUI drag.
    /// Controller: a ray from the controller, pressed with the trigger.
    /// </summary>
    public class SpatialUiPointer : MonoBehaviour, IUIInteractor
    {
        public enum Source { LeftFingertip, RightFingertip, LeftController, RightController }

        public Source source;
        [Tooltip("For fingertips: the hand to read.")]
        public Hand hand;
        [Tooltip("Optional line drawn along a controller ray.")]
        public LineRenderer rayLine;

        [Tooltip("How close (metres) a fingertip must be to a panel before it counts as hovering.")]
        public float hoverDistance = 0.06f;
        [Tooltip("The fingertip presses when it is this close to the panel surface, or past it (metres).")]
        public float pressDistance = 0.008f;
        [Tooltip("A press ends when the fingertip pulls back further than this (metres).")]
        public float releaseDistance = 0.018f;
        public float rayLength = 5f;

        /// <summary>The fingertip is pressing a panel (other systems, like map pinching, can stand down).</summary>
        public bool PressingPanel { get; private set; }
        public static bool AnyFingertipOnPanel { get; private set; }
        static int _anyFrame;

        XRUIInputModule _module;
        bool _registered;
        bool _active, _pressed;
        Vector3 _origin, _end;
        Quaternion _orientation = Quaternion.identity;
        InputAction _pos, _rot, _trigger;

        static readonly List<Canvas> Canvases = new List<Canvas>();
        static float _nextCanvasScan;

        bool IsFingertip => source == Source.LeftFingertip || source == Source.RightFingertip;

        void OnEnable()
        {
            if (IsFingertip) return;
            string side = source == Source.LeftController ? "{LeftHand}" : "{RightHand}";
            _pos = new InputAction("pos", InputActionType.Value, $"<XRController>{side}/devicePosition");
            _rot = new InputAction("rot", InputActionType.Value, $"<XRController>{side}/deviceRotation");
            _trigger = new InputAction("trigger", InputActionType.Button, $"<XRController>{side}/{{TriggerButton}}");
            _pos.Enable(); _rot.Enable(); _trigger.Enable();
        }

        void OnDisable()
        {
            if (_registered && _module != null) _module.UnregisterInteractor(this);
            _registered = false;
            foreach (var a in new[] { _pos, _rot, _trigger }) { if (a == null) continue; a.Disable(); a.Dispose(); }
            _pos = _rot = _trigger = null;
            if (rayLine != null) rayLine.enabled = false;
        }

        void Update()
        {
            if (!_registered) Register();
            if (_anyFrame != Time.frameCount) { _anyFrame = Time.frameCount; AnyFingertipOnPanel = false; }

            if (IsFingertip) UpdateFingertip();
            else UpdateController();

            if (rayLine != null)
            {
                rayLine.enabled = _active && !IsFingertip;
                if (rayLine.enabled) { rayLine.SetPosition(0, _origin); rayLine.SetPosition(1, _end); }
            }
        }

        void Register()
        {
            if (_module == null)
            {
                var es = EventSystem.current != null ? EventSystem.current : FindAnyObjectByType<EventSystem>();
                if (es != null) _module = es.GetComponent<XRUIInputModule>();
            }
            if (_module == null) return;
            _module.RegisterInteractor(this);
            _registered = true;
        }

        void UpdateFingertip()
        {
            _active = false;
            PressingPanel = false;
            if (hand == null || !hand.GetJointPose(HandJointId.HandIndexTip, out Pose tip)) { _pressed = false; return; }

            Canvas best = null;
            float bestFront = float.MaxValue;
            foreach (var c in WorldCanvases())
            {
                Transform t = c.transform;
                // uGUI is read from its -Z side: positive "front" means the fingertip is on the reading side.
                float front = Vector3.Dot(t.position - tip.position, t.forward);
                if (front > hoverDistance || front < -0.03f) continue;
                Vector3 local = t.InverseTransformPoint(tip.position);
                Rect r = ((RectTransform)t).rect;
                if (!r.Contains(new Vector2(local.x, local.y))) continue;
                if (Mathf.Abs(front) < Mathf.Abs(bestFront)) { best = c; bestFront = front; }
            }
            if (best == null) { _pressed = false; return; }

            Vector3 fwd = best.transform.forward;
            _origin = tip.position - fwd * 0.05f;
            _end = tip.position + fwd * (Mathf.Max(bestFront, 0f) + 0.03f);
            _orientation = Quaternion.LookRotation(fwd, best.transform.up);
            _active = true;

            _pressed = _pressed ? bestFront < releaseDistance : bestFront < pressDistance;
            PressingPanel = _pressed;
            AnyFingertipOnPanel |= true;
        }

        void UpdateController()
        {
            bool wasPressed = _pressed;
            _active = false;
            _pressed = false;
            if (_pos == null || _pos.controls.Count == 0 || _rot.controls.Count == 0) return;
            Transform space = Hand.TrackingSpace;
            if (space == null) return;
            _origin = space.TransformPoint(_pos.ReadValue<Vector3>());
            _orientation = space.rotation * _rot.ReadValue<Quaternion>();
            _end = _origin + _orientation * Vector3.forward * rayLength;
            _pressed = _trigger.IsPressed();
            _active = true;
            if (_pressed && !wasPressed) PickOnMap();
        }

        TouchPicker _picker;

        /// <summary>The trigger was pulled: if the ray is not on a panel, pick the building it points at.</summary>
        void PickOnMap()
        {
            if (_picker == null) _picker = FindAnyObjectByType<TouchPicker>();
            if (_picker == null) return;
            var ray = new Ray(_origin, _orientation * Vector3.forward);
            foreach (var c in WorldCanvases())
            {
                Transform t = c.transform;
                if (!new Plane(t.forward, t.position).Raycast(ray, out float d) || d > rayLength) continue;
                Vector3 local = t.InverseTransformPoint(ray.GetPoint(d));
                if (c.GetComponent<UnityEngine.UI.GraphicRaycaster>() == null && c.GetComponent<TrackedDeviceGraphicRaycaster>() == null) continue;
                if (((RectTransform)t).rect.Contains(new Vector2(local.x, local.y))) return;
            }
            _picker.PickAlong(ray, rayLength);
        }

        static List<Canvas> WorldCanvases()
        {
            if (Time.unscaledTime >= _nextCanvasScan)
            {
                _nextCanvasScan = Time.unscaledTime + 0.5f;
                Canvases.Clear();
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                    if (c.renderMode == RenderMode.WorldSpace && c.isRootCanvas) Canvases.Add(c);
            }
            for (int i = Canvases.Count - 1; i >= 0; i--)
                if (Canvases[i] == null || !Canvases[i].isActiveAndEnabled) Canvases.RemoveAt(i);
            return Canvases;
        }

        // ---------------------------------------------------------------- IUIInteractor

        public void UpdateUIModel(ref TrackedDeviceModel model)
        {
            if (!isActiveAndEnabled) return;
            model.position = _origin;
            model.orientation = _orientation;
            model.select = _active && _pressed;
            model.raycastLayerMask = ~0;
            model.interactionType = UIInteractionType.Ray;
            var points = model.raycastPoints;
            if (points == null) { points = new List<Vector3>(2); model.raycastPoints = points; }
            points.Clear();
            if (_active)
            {
                points.Add(_origin);
                points.Add(_end);
            }
        }

        public bool TryGetUIModel(out TrackedDeviceModel model)
        {
            if (_module != null) return _module.GetTrackedDeviceModel(this, out model);
            model = TrackedDeviceModel.invalid;
            return false;
        }
    }
}
