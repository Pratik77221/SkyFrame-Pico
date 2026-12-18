using System;
using UnityEngine;
using UnityEngine.UI;

namespace SkyFrame.Interaction
{
    /// <summary>
    /// A world-space button that can be poked with a fingertip, selected with a
    /// controller ray, or clicked with the mouse in the Editor.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class SpatialButton : MonoBehaviour
    {
        public Action OnPressed;
        /// <summary>Called with the world point that was touched or hit (for tracks and sliders).</summary>
        public Action<Vector3> OnPressedAt;
        /// <summary>
        /// When true, <see cref="OnPressedAt"/> keeps firing while the finger stays on the button or the
        /// trigger or mouse button is held, so the user can drag along it. Used by the timeline.
        /// </summary>
        public bool Continuous;

        public Image Background;
        public Color Normal = new Color(0.16f, 0.18f, 0.24f, 0.92f);
        public Color Hover = new Color(0.30f, 0.42f, 0.70f, 0.95f);
        public Color Pressed = new Color(0.98f, 0.70f, 0.25f, 1f);

        float _hoverUntil;
        float _pressedUntil;
        float _cooldownUntil;

        public void SetHover() => _hoverUntil = Time.unscaledTime + 0.1f;

        /// <summary>A new press (fingertip entered, trigger or mouse went down).</summary>
        public void Press() => Press(transform.position);

        public void Press(Vector3 worldPoint)
        {
            if (Time.unscaledTime < _cooldownUntil) return;
            _cooldownUntil = Time.unscaledTime + (Continuous ? 0f : 0.35f);
            _pressedUntil = Time.unscaledTime + 0.2f;
            OnPressed?.Invoke();
            OnPressedAt?.Invoke(worldPoint);
        }

        /// <summary>The press is still held at this point. Only continuous buttons react.</summary>
        public void Hold(Vector3 worldPoint)
        {
            if (!Continuous) return;
            _pressedUntil = Time.unscaledTime + 0.1f;
            OnPressedAt?.Invoke(worldPoint);
        }

        void Update()
        {
            if (Background == null) return;
            float now = Time.unscaledTime;
            Background.color = now < _pressedUntil ? Pressed : now < _hoverUntil ? Hover : Normal;
        }
    }
}
