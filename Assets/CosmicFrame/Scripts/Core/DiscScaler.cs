using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Resize the map with two hands: pinch its rim with both hands and pull them apart or push them
    /// together. The map stays where it is and only changes size; the panels follow.
    /// </summary>
    public class DiscScaler : MonoBehaviour
    {
        public TabletopStage stage;
        public Hand handA, handB;
        [Tooltip("How close to the rim a pinch has to be to grab it, in metres.")]
        public float rimReach = 0.09f;
        [Tooltip("Smallest and largest map, as stage scale (1 = 80 cm wide).")]
        public float minScale = 0.4f, maxScale = 1.75f;

        public bool Scaling { get; private set; }

        float _startDistance, _startScale;

        void Update()
        {
            bool a = Grip(handA, out Vector3 pa), b = Grip(handB, out Vector3 pb);
            if (HandMenu.AnyOpen || PanelGrab.AnyGrabbed) a = b = false;   // the menu is open, or a panel is being moved
            Drive(a, pa, b, pb);
        }

        /// <summary>
        /// True while the rim is being held, or a pinching hand is right at it. Target picking asks this
        /// so that grabbing the rim never drops a target on the map by accident.
        /// </summary>
        public bool BlockingNow()
        {
            if (Scaling) return true;
            return (Grip(handA, out Vector3 pa) && AtRim(pa)) || (Grip(handB, out Vector3 pb) && AtRim(pb));
        }

        /// <summary>One step of the gesture. Public so it can be driven without a headset.</summary>
        public void Drive(bool pinchA, Vector3 a, bool pinchB, Vector3 b)
        {
            if (stage == null || !stage.gameObject.activeInHierarchy) return;
            if (!Scaling)
            {
                if (!(pinchA && pinchB && AtRim(a) && AtRim(b))) return;
                _startDistance = Flat(a, b);
                if (_startDistance < 0.05f) return;
                _startScale = stage.transform.localScale.x;
                Scaling = true;
                Sfx.Play(SfxId.Tick);
                return;
            }

            if (!(pinchA && pinchB))
            {
                Scaling = false;
                Sfx.Play(SfxId.Select);
                return;
            }
            stage.SetScale(Mathf.Clamp(_startScale * Flat(a, b) / _startDistance, minScale, maxScale));
        }

        /// <summary>Is this point at the map's rim (within reach of it, about table height)?</summary>
        public bool AtRim(Vector3 world)
        {
            float s = stage.transform.localScale.x;
            Vector3 local = stage.transform.InverseTransformPoint(world);      // in full-size map units
            float fromRim = Mathf.Abs(new Vector2(local.x, local.z).magnitude - stage.discRadius) * s;
            float height = local.y * s;
            return fromRim <= rimReach && height > -0.08f && height < 0.16f;
        }

        static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        static bool Grip(Hand hand, out Vector3 point)
        {
            point = default;
            if (hand == null || !hand.IsConnected || !hand.IsTrackedDataValid || !hand.GetIndexFingerIsPinching()) return false;
            if (!hand.GetJointPose(HandJointId.HandIndexTip, out Pose index) || !hand.GetJointPose(HandJointId.HandThumbTip, out Pose thumb)) return false;
            point = (index.position + thumb.position) * 0.5f;
            return true;
        }
    }
}
