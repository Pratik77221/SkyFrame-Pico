using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Presents everything on the map (all tile colliders) as one surface, so a hand or controller
    /// can point at or pinch any building on the disc.
    /// </summary>
    public class MapSurface : MonoBehaviour
    {
        public TabletopStage stage;
        public Transform mapRoot;

        static readonly RaycastHit[] Hits = new RaycastHit[128];

        public Transform Transform => transform;

        public bool Raycast(in Ray ray, out SurfaceHit hit, float maxDistance = 0)
        {
            hit = default;
            if (stage == null || mapRoot == null) return false;
            float max = maxDistance > 0f ? maxDistance : 10f;
            int n = Physics.RaycastNonAlloc(ray, Hits, max, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            float r = stage.discRadius;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = Hits[i];
                if (h.distance >= best || !h.collider.transform.IsChildOf(mapRoot)) continue;
                Vector3 lp = stage.transform.InverseTransformPoint(h.point);
                if (lp.x * lp.x + lp.z * lp.z > r * r) continue;
                best = h.distance;
                hit = new SurfaceHit { Point = h.point, Normal = h.normal, Distance = h.distance };
            }
            return best < float.MaxValue;
        }

        /// <summary>The top of the map straight above or below a position: the roof over it, or the ground where there is none.</summary>
        public bool Top(Vector3 world, out Vector3 top)
        {
            top = default;
            if (stage == null) return false;
            Transform st = stage.transform;
            float s = Mathf.Max(1e-6f, st.localScale.x);
            Vector3 local = st.InverseTransformPoint(world);
            const float above = 3f;   // metres over the table: higher than any building at any map size
            Vector3 start = st.TransformPoint(new Vector3(local.x, above / s, local.z));
            if (!Raycast(new Ray(start, -st.up), out SurfaceHit hit, above + 0.2f)) return false;
            top = hit.Point;
            return true;
        }

        public bool ClosestSurfacePoint(in Vector3 point, out SurfaceHit hit, float maxDistance = 0)
        {
            hit = default;
            if (stage == null) return false;
            Vector3 lp = stage.transform.InverseTransformPoint(point);
            lp.y = 0f;
            float r = stage.discRadius;
            if (lp.sqrMagnitude > r * r) lp = lp.normalized * r;
            Vector3 wp = stage.transform.TransformPoint(lp);
            hit = new SurfaceHit { Point = wp, Normal = stage.transform.up, Distance = Vector3.Distance(point, wp) };
            return maxDistance <= 0f || hit.Distance <= maxDistance;
        }
    }
}
