#if COSMICFRAME_MRUK
using Meta.XR.MRUtilityKit;
#endif
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Puts the planning disc on the user's real table. On Quest it can use MR Utility Kit scene data;
    /// on PICO the user places it with both hands (TablePlacement), and until then it floats at table height in front of the user.
    /// Stage axes: +X = east, +Y = up, +Z = north (of the miniature map).
    /// </summary>
    public class TabletopStage : MonoBehaviour
    {
        [Tooltip("Radius of the map disc in metres at stage scale 1.")]
        public float discRadius = 0.4f;
        [Tooltip("Where the disc sits (relative to the head at start) when no table is found.")]
        public Vector3 fallbackOffset = new Vector3(0f, -0.45f, 0.65f);
        [Tooltip("Free margin kept between the disc and the table edge, in metres.")]
        public float tableMargin = 0.03f;

        public bool PlacedOnTable { get; private set; }

        void Start()
        {
            if (!_manual) PlaceFallback();
#if COSMICFRAME_MRUK
            if (MRUK.Instance != null) MRUK.Instance.RegisterSceneLoadedCallback(PlaceOnTable);
#endif
        }

        Transform Head => Camera.main != null ? Camera.main.transform : null;

        void PlaceFallback()
        {
            var head = Head;
            Vector3 origin = head != null ? head.position : new Vector3(0f, 1.2f, 0f);
            Vector3 fwd = head != null ? Vector3.ProjectOnPlane(head.forward, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = origin + right * fallbackOffset.x + Vector3.up * fallbackOffset.y + fwd * fallbackOffset.z;
            pos.y = Mathf.Max(pos.y, 0.4f);
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, Vector3.up));
            transform.localScale = Vector3.one;
        }

        bool _manual;

        /// <summary>Placement chosen by the user (hands on the table). Overrides automatic table finding from then on.</summary>
        public void PlaceManually(Vector3 centre, Vector3 forward, float scale)
        {
            _manual = true;
            transform.SetPositionAndRotation(centre, Quaternion.LookRotation(forward, Vector3.up));
            transform.localScale = Vector3.one * scale;
            PlacedOnTable = true;
        }

        /// <summary>Size chosen by the user (two hands on the rim). Automatic table fitting stops from then on.</summary>
        public void SetScale(float scale)
        {
            _manual = true;
            transform.localScale = Vector3.one * scale;
        }

#if COSMICFRAME_MRUK
        void PlaceOnTable()
        {
            if (_manual) return;
            var room = MRUK.Instance.GetCurrentRoom();
            if (room == null) return;

            // Prefer the table nearest to the user; fall back to the largest one.
            MRUKAnchor best = null;
            float bestDist = float.MaxValue;
            var head = Head;
            foreach (var a in room.Anchors)
            {
                if (!a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE)) continue;
                float d = head != null ? Vector3.Distance(TopCentre(a, out _), head.position) : 0f;
                if (d < bestDist) { bestDist = d; best = a; }
            }
            if (best == null) best = room.FindLargestSurface(MRUKAnchor.SceneLabels.TABLE);
            if (best == null) return;

            Vector3 top = TopCentre(best, out float minSide);
            Vector3 fwd = head != null ? Vector3.ProjectOnPlane(top - head.position, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            transform.SetPositionAndRotation(top, Quaternion.LookRotation(fwd.normalized, Vector3.up));

            // Shrink the disc if the table is smaller than it.
            float fit = (minSide * 0.5f - tableMargin) / discRadius;
            transform.localScale = Vector3.one * Mathf.Clamp(fit, 0.35f, 1f);
            PlacedOnTable = true;
        }

        /// <summary>World-space centre of the top face of an anchor, and the shorter horizontal side length.</summary>
        static Vector3 TopCentre(MRUKAnchor a, out float minSide)
        {
            var t = a.transform;
            if (a.VolumeBounds.HasValue)
            {
                Bounds b = a.VolumeBounds.Value;
                Vector3 c = t.TransformPoint(b.center);
                float topY = float.MinValue;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    topY = Mathf.Max(topY, t.TransformPoint(corner).y);
                }
                // The two horizontal sides are the two largest world-space extents that are not vertical.
                Vector3 sx = t.TransformVector(new Vector3(b.size.x, 0, 0));
                Vector3 sy = t.TransformVector(new Vector3(0, b.size.y, 0));
                Vector3 sz = t.TransformVector(new Vector3(0, 0, b.size.z));
                minSide = MinHorizontal(sx, sy, sz);
                return new Vector3(c.x, topY, c.z);
            }
            if (a.PlaneRect.HasValue)
            {
                Rect r = a.PlaneRect.Value;
                minSide = Mathf.Min(r.width, r.height);
                return t.TransformPoint(new Vector3(r.center.x, r.center.y, 0f));
            }
            minSide = 1f;
            return t.position;
        }

#endif

        static float MinHorizontal(Vector3 a, Vector3 b, Vector3 c)
        {
            // Drop the most vertical axis, return the shorter of the other two.
            float va = Mathf.Abs(a.normalized.y), vb = Mathf.Abs(b.normalized.y), vc = Mathf.Abs(c.normalized.y);
            if (va >= vb && va >= vc) return Mathf.Min(b.magnitude, c.magnitude);
            if (vb >= va && vb >= vc) return Mathf.Min(a.magnitude, c.magnitude);
            return Mathf.Min(a.magnitude, b.magnitude);
        }
    }
}
