using CesiumForUnity;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Stops Cesium from loading map tiles that lie wholly outside the chosen radius, so only the
    /// area on the disc (plus a small margin) is downloaded and drawn.
    /// </summary>
    public class DiscTileExcluder : CesiumTileExcluder
    {
        public PlanState plan;
        [Tooltip("Extra ground kept beyond the disc edge, in metres.")]
        public float marginM = 120f;

        public override bool ShouldExclude(Cesium3DTile tile)
        {
            // Bounds are in this object's local frame: metres east (x), up (y), north (z) from the map centre.
            Bounds b = tile.bounds;
            float dx = Mathf.Max(Mathf.Abs(b.center.x) - b.extents.x, 0f);
            float dz = Mathf.Max(Mathf.Abs(b.center.z) - b.extents.z, 0f);
            float r = (plan != null ? plan.radiusM : 1000f) + marginM;
            return dx * dx + dz * dz > r * r;
        }
    }
}
