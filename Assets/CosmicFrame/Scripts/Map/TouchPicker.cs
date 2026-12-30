using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Choose the target by pinching it: bring thumb and index finger to a building and pinch.
    ///
    /// While the fingers are at the map a ring shows what the pinch will pick: the highest point right
    /// under and around the fingers, so a thin spire is caught without having to hit it exactly. Closing
    /// the fingers moves them a little, so the pick is taken from where they were aiming a moment before
    /// the pinch. This is the only way to pick: a hand held well above the buildings is not aiming at
    /// anything, and there is no pointing ray on the map.
    /// </summary>
    public class TouchPicker : MonoBehaviour
    {
        public MapSurface surface;
        public TabletopStage stage;
        public AlignmentController alignment;
        public Hand handA, handB;
        [Tooltip("Ring shown on the point the pinch will pick.")]
        public Transform touchDot;
        public DiscScaler scaler;
        public TablePlacement placement;

        [Tooltip("How far above a building's top the fingers may be and still aim at it, in metres. Fingers beside or below the top always count.")]
        public float reach = 0.04f;
        [Tooltip("The highest point within this distance of the fingers (across the table, in metres) is the one aimed at.")]
        public float snapRadius = 0.008f;
        [Tooltip("Pinches this close to the rim are ignored, because the rim is grabbed to resize the map.")]
        public float rimMargin = 0.03f;
        [Tooltip("Closing the fingers moves them. The pick is where they were aiming this long before the pinch, in seconds.")]
        public float pinchLead = 0.1f;

        /// <summary>What one hand has been aiming at over the last moments.</summary>
        class Aiming
        {
            const int Size = 24;
            readonly float[] _times = new float[Size];
            readonly Vector3[] _points = new Vector3[Size];
            int _head, _count;
            public bool wasPinching, armed;
            public int Count => _count;

            public void Push(float time, Vector3 point)
            {
                _times[_head] = time;
                _points[_head] = point;
                _head = (_head + 1) % Size;
                if (_count < Size) _count++;
            }

            /// <summary>Forgets what was aimed at before a given time.</summary>
            public void Forget(float before)
            {
                while (_count > 0 && _times[(_head - _count + Size) % Size] < before) _count--;
            }

            public void Clear() => _count = 0;

            /// <summary>Where the hand was aiming at a given time: the latest point no later than it, or the oldest kept.</summary>
            public Vector3 At(float time)
            {
                int oldest = (_head - _count + Size) % Size;
                Vector3 point = _points[oldest];
                for (int i = 0; i < _count; i++)
                {
                    int k = (oldest + i) % Size;
                    if (_times[k] > time) break;
                    point = _points[k];
                }
                return point;
            }
        }

        readonly Aiming _a = new Aiming(), _b = new Aiming();
        float _lastAim = -10f;
        bool _shown;

        /// <summary>True while a hand is at the map, aiming a pinch. The pointing ray stays out of it then.</summary>
        public bool IsTouching => Time.unscaledTime - _lastAim < 0.35f;

        void Update()
        {
            _shown = false;
            float now = Time.unscaledTime;
            bool hasA = Fingers(handA, out Vector3 a, out bool pinchA), hasB = Fingers(handB, out Vector3 b, out bool pinchB);
            Step(_a, hasA, a, pinchA, now);
            Step(_b, hasB, b, pinchB, now);
            if (touchDot != null && touchDot.gameObject.activeSelf != _shown) touchDot.gameObject.SetActive(_shown);
        }

        /// <summary>One step for one hand, with the fingers' position and whether they are pinched. Lets the gesture be tested without a headset.</summary>
        public bool Drive(bool firstHand, bool tracked, Vector3 fingers, bool pinching, float now)
        {
            _shown = false;
            return Step(firstHand ? _a : _b, tracked, fingers, pinching, now);
        }

        bool Busy => (scaler != null && scaler.Scaling) || (placement != null && placement.Placing) || HandMenu.AnyOpen || PanelGrab.AnyGrabbed;

        float _lastBusy = -10f;

        void LateUpdate()
        {
            if (Busy) _lastBusy = Time.unscaledTime;
        }

        /// <summary>
        /// Picks the building a controller points at, when its trigger is pulled. Hands pick by pinching at
        /// the map; this is for controllers, which cannot. The trigger pull that ends placing or resizing
        /// the map does not count.
        /// </summary>
        public bool PickAlong(Ray ray, float maxDistance)
        {
            if (Busy || Time.unscaledTime - _lastBusy < 0.3f || surface == null || alignment == null) return false;
            if (!surface.Raycast(ray, out SurfaceHit hit, maxDistance)) return false;
            alignment.SetTargetWorld(hit.Point);
            return true;
        }

        bool Step(Aiming hand, bool tracked, Vector3 fingers, bool pinching, float now)
        {
            bool busy = Busy;
            if (busy || !tracked)
            {
                // A pinch held through placing or resizing must open before it can pick anything.
                if (busy) hand.armed = false;
                hand.Clear();
                hand.wasPinching = tracked && pinching;
                return false;
            }
            if (!pinching) hand.armed = true;

            hand.Forget(now - 0.3f);
            bool atRim = scaler != null && scaler.AtRim(fingers);
            // At the rim the hand is about to grab the map, not pick: forget what it aimed at on the way there,
            // so the pinch that starts the resize cannot pick a building from a moment ago.
            if (atRim) hand.Clear();
            else if (Aim(fingers, out Vector3 point))
            {
                hand.Push(now, point);
                _lastAim = now;
                _shown = true;
                if (touchDot != null) touchDot.position = hand.At(now);
            }

            bool picked = false;
            if (pinching && !hand.wasPinching && hand.armed && hand.Count > 0)
            {
                hand.armed = false;   // one pick for one pinch
                if (alignment != null) alignment.SetTargetWorld(hand.At(now - pinchLead));
                picked = true;
            }
            hand.wasPinching = pinching;
            return picked;
        }

        /// <summary>
        /// What would a pinch here pick? The highest point of the map under and around the fingers, as long as
        /// the fingers are not well above it.
        /// </summary>
        public bool Aim(Vector3 fingers, out Vector3 point)
        {
            point = default;
            if (surface == null || stage == null) return false;
            Transform st = stage.transform;
            float s = st.localScale.x;
            Vector3 local = st.InverseTransformPoint(fingers);
            float fromCentre = new Vector2(local.x, local.z).magnitude * s;
            if (fromCentre > stage.discRadius * s - rimMargin) return false;
            float fingersUp = local.y * s;                 // metres above the table
            if (fingersUp < -0.03f || fingersUp > 1.4f) return false;

            float best = float.MinValue;
            for (int i = 0; i < 19; i++)
            {
                // The middle, then six points halfway out, then twelve on the edge of the search circle.
                float ring = i == 0 ? 0f : i <= 6 ? snapRadius * 0.5f : snapRadius;
                float angle = i == 0 ? 0f : i <= 6 ? (i - 1) * Mathf.PI / 3f : (i - 7) * Mathf.PI / 6f;
                Vector3 at = st.TransformPoint(new Vector3(local.x + Mathf.Cos(angle) * ring / s, local.y, local.z + Mathf.Sin(angle) * ring / s));
                if (!surface.Top(at, out Vector3 top)) continue;
                float topUp = st.InverseTransformPoint(top).y * s;
                if (fingersUp > topUp + reach) continue;   // the fingers are well above this roof: not aiming at it
                if (topUp <= best) continue;
                best = topUp;
                point = top;
            }
            return best > float.MinValue;
        }

        /// <summary>Where the pinch is: halfway between the tips of thumb and index finger.</summary>
        static bool Fingers(Hand hand, out Vector3 fingers, out bool pinching)
        {
            fingers = default;
            pinching = false;
            if (hand == null || !hand.IsConnected || !hand.IsTrackedDataValid) return false;
            if (!hand.GetJointPose(HandJointId.HandIndexTip, out Pose index) || !hand.GetJointPose(HandJointId.HandThumbTip, out Pose thumb)) return false;
            fingers = (index.position + thumb.position) * 0.5f;
            pinching = hand.GetIndexFingerIsPinching();
            return true;
        }
    }
}
