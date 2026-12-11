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
        public Image Background;
        public Color Normal = new Color(0.16f, 0.18f, 0.24f, 0.92f);
        public Color Hover = new Color(0.30f, 0.42f, 0.70f, 0.95f);
        public Color Pressed = new Color(0.98f, 0.70f, 0.25f, 1f);

        float _hoverUntil;
        float _pressedUntil;
        float _cooldownUntil;

        public void SetHover() => _hoverUntil = Time.unscaledTime + 0.1f;

        public void Press()
        {
            if (Time.unscaledTime < _cooldownUntil) return;
            _cooldownUntil = Time.unscaledTime + 0.35f;
            _pressedUntil = Time.unscaledTime + 0.2f;
            OnPressed?.Invoke();
        }

        void Update()
        {
            if (Background == null) return;
            float now = Time.unscaledTime;
            Background.color = now < _pressedUntil ? Pressed : now < _hoverUntil ? Hover : Normal;
        }
    }
}
