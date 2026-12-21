using System;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// Moving the panels by hand, the way windows are moved in the headset's own apps: reach out, pinch a
    /// panel with thumb and index finger, and carry it anywhere (left, right, up, down, nearer, further).
    /// Let go and it stays. The whole group the panel belongs to comes along and keeps facing the user
    /// (see PanelLayout.MoveWing). There are no grab bars and no ray: the hand has to be at the panel.
    ///
    /// A pinch takes hold if it starts on a panel: anywhere on its face or just past its edges, but not on
    /// the time slider (which is dragged the same way). While a panel is carried its buttons do not react,
    /// so letting go never presses one by accident; buttons are pressed with a fingertip, or from a
    /// distance with the ray, as before. The pinch is read straight from the tracked hands, as the map's
    /// two-hand resize does (DiscScaler).
    /// </summary>
    [DefaultExecutionOrder(-200)]   // before the map pickers ask whether a panel is being moved
    public class PanelGrab : MonoBehaviour
    {
        /// <summary>True while any panel is being moved. The map ignores the hands meanwhile.</summary>
        public static bool AnyGrabbed { get; private set; }
        /// <summary>Raised when a panel that was carried is let go.</summary>
        public static event Action Carried;

        /// <summary>Panels that move together. Whichever of them is showing can be taken hold of.</summary>
        [Serializable]
        public class Group
        {
            [Tooltip("PanelLayout.Bottom, Left or Right.")]
            public int wing;
            public RectTransform[] panels;
        }

        public PanelLayout layout;
        public DiscScaler scaler;
        public Hand handA, handB;
        public Group[] groups;

        [Header("Where a pinch counts as being on a panel, in metres")]
        [Tooltip("In front of the panel's surface (towards the user).")]
        public float reachFront = 0.07f;
        [Tooltip("Behind the panel's surface.")]
        public float reachBehind = 0.05f;
        [Tooltip("Past the panel's edges.")]
        public float edgeMargin = 0.03f;
        [Tooltip("The hand has to move this far before the panel follows, so a brief pinch does not nudge it.")]
        public float startDistance = 0.012f;
        [Tooltip("The carried panels' buttons stay deaf this long after letting go, in seconds.")]
        public float deafAfter = 0.25f;

        class Hold
        {
            public bool wasPinching;
            public int group = -1;
            public bool moving;
            public Vector3 startHand, startAnchor;
        }

        float[] _deafUntil;

        readonly Hold[] _holds = { new Hold(), new Hold() };

        /// <summary>Which group a hand (0 or 1) is carrying, or -1.</summary>
        public int Carrying(int hand) => _holds[hand].group;

        void OnDisable()
        {
            foreach (var h in _holds) { h.group = -1; h.wasPinching = false; }
            AnyGrabbed = false;
            if (groups != null) for (int g = 0; g < groups.Length; g++) Deaf(g, false);
        }

        void LateUpdate()
        {
            // Buttons of a group answer again a moment after it has been let go.
            if (groups == null || _deafUntil == null) return;
            for (int g = 0; g < groups.Length; g++)
                if (_deafUntil[g] > 0f && Time.unscaledTime >= _deafUntil[g] && _holds[0].group != g && _holds[1].group != g)
                {
                    _deafUntil[g] = 0f;
                    Deaf(g, false);
                }
        }

        /// <summary>While a group is carried, pointers pass through its panels: nothing on them can be pressed.</summary>
        void Deaf(int g, bool deaf)
        {
            var panels = groups[g].panels;
            if (panels == null) return;
            foreach (var p in panels)
            {
                if (p == null) continue;
                var cg = p.GetComponent<CanvasGroup>();
                if (cg == null) { if (!deaf) continue; cg = p.gameObject.AddComponent<CanvasGroup>(); }
                cg.blocksRaycasts = !deaf;
            }
        }

        void Update()
        {
            bool a = Grip(handA, out Vector3 pa), b = Grip(handB, out Vector3 pb);
            Drive(0, a, pa);
            Drive(1, b, pb);
        }

        /// <summary>One hand's pinch for this frame (world space). Public so it can be driven without a headset.</summary>
        public void Drive(int hand, bool pinching, Vector3 world)
        {
            if (layout == null || groups == null) return;
            Hold h = _holds[hand];
            if (h.group >= 0)
            {
                if (!pinching || HandMenu.AnyOpen)
                {
                    if (_deafUntil == null) _deafUntil = new float[groups.Length];
                    _deafUntil[h.group] = Time.unscaledTime + deafAfter;
                    if (h.moving)
                    {
                        Sfx.Play(SfxId.Select);
                        Carried?.Invoke();
                    }
                    h.group = -1;
                }
                else
                {
                    Vector3 now = Local(world);
                    if (!h.moving && Vector3.Distance(now, h.startHand) >= startDistance)
                    {
                        h.moving = true;
                        h.startHand = now;   // follow from here, without a jump
                        Sfx.Play(SfxId.Tick);
                    }
                    if (h.moving)
                    {
                        var cam = Camera.main;
                        Vector3 head = cam != null ? Local(cam.transform.position) : new Vector3(0f, 0.55f, -0.75f);
                        layout.MoveWing(groups[h.group].wing, h.startAnchor + (now - h.startHand), head);
                    }
                }
            }
            else if (pinching && !h.wasPinching && CanStart())
            {
                // Only a pinch that begins on a panel takes hold of it.
                int g = Find(world);
                if (g >= 0 && _holds[1 - hand].group != g)
                {
                    h.group = g;
                    h.moving = false;
                    h.startHand = Local(world);
                    h.startAnchor = layout.Anchor(groups[g].wing);
                    Deaf(g, true);
                }
            }
            h.wasPinching = pinching;
            AnyGrabbed = _holds[0].group >= 0 || _holds[1].group >= 0;
        }

        bool CanStart() => !HandMenu.AnyOpen && layout.Visible && (scaler == null || !scaler.Scaling);

        Vector3 Local(Vector3 world) => layout.transform.InverseTransformPoint(world);

        /// <summary>The group whose showing panel this point is on (and not on a slider), or -1.</summary>
        int Find(Vector3 world)
        {
            for (int g = 0; g < groups.Length; g++)
            {
                var panels = groups[g].panels;
                if (panels == null) continue;
                foreach (var p in panels)
                    if (OnPanel(p, world)) return g;
            }
            return -1;
        }

        bool OnPanel(RectTransform p, Vector3 world)
        {
            if (p == null || !p.gameObject.activeInHierarchy) return false;
            Vector3 l = p.InverseTransformPoint(world);       // panel units (mm), +z away from the user
            float unit = Mathf.Max(1e-6f, p.lossyScale.x);    // metres per panel unit
            float depth = l.z * unit;
            if (depth < -reachFront || depth > reachBehind) return false;
            Rect r = p.rect;
            float m = edgeMargin / unit;
            if (l.x < r.xMin - m || l.x > r.xMax + m || l.y < r.yMin - m || l.y > r.yMax + m) return false;
            return !OverSlider(p, world);
        }

        /// <summary>Whether the point lies over a slider of this panel (a slider is dragged with the same pinch).</summary>
        static bool OverSlider(RectTransform panel, Vector3 world)
        {
            foreach (var s in panel.GetComponentsInChildren<Slider>())
            {
                if (!s.isActiveAndEnabled) continue;
                var rt = (RectTransform)s.transform;
                Vector3 p = rt.InverseTransformPoint(world);
                if (rt.rect.Contains(new Vector2(p.x, p.y))) return true;
            }
            return false;
        }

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
