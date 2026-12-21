using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Parent of everything measured in real-world metres (the 3D map, pins, the alignment beam).
    /// Keeps the chosen radius of real ground fitted to the table disc: 1 unit inside = 1 metre on site.
    /// Local axes: +X east, +Y up, +Z north.
    /// </summary>
    public class MapRoot : MonoBehaviour
    {
        public PlanState plan;
        public TabletopStage stage;

        /// <summary>Stage metres per real-world metre (for example 0.0004 at a 1 km radius).</summary>
        public float MetresToStage => stage != null && plan != null ? stage.discRadius / plan.radiusM : 0.0004f;

        void OnEnable()
        {
            if (plan != null) plan.Changed += Apply;
            Apply();
        }

        void OnDisable()
        {
            if (plan != null) plan.Changed -= Apply;
        }

        public void Apply()
        {
            transform.localScale = Vector3.one * MetresToStage;
        }
    }
}
