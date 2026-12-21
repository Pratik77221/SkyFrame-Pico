using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>Shows how much real ground the disc covers and lets the user widen or narrow it.</summary>
    public class RadiusControl : MonoBehaviour
    {
        public PlanState plan;
        public TMP_Text label;
        public Button smallerButton, largerButton;

        static readonly float[] Steps = { 200f, 300f, 500f, 750f, 1000f, 1500f, 2000f, 3000f };

        void Awake()
        {
            smallerButton.onClick.AddListener(() => Step(-1));
            largerButton.onClick.AddListener(() => Step(1));
        }

        void OnEnable()
        {
            plan.Changed += Refresh;
            Refresh();
        }

        void OnDisable() => plan.Changed -= Refresh;

        void Step(int dir)
        {
            Sfx.Play(SfxId.Tap);
            float r = plan.radiusM;
            if (dir > 0)
            {
                foreach (float s in Steps) if (s > r + 1f) { plan.SetRadius(s); return; }
            }
            else
            {
                for (int i = Steps.Length - 1; i >= 0; i--) if (Steps[i] < r - 1f) { plan.SetRadius(Steps[i]); return; }
            }
        }

        void Refresh()
        {
            float r = plan.radiusM;
            label.text = r >= 1000f ? $"{r / 1000f:0.##} km" : $"{r:F0} m";   // the caption "Map radius" sits above it
            smallerButton.interactable = r > Steps[0] + 1f;
            largerButton.interactable = r < Steps[Steps.Length - 1] - 1f;
        }
    }
}
