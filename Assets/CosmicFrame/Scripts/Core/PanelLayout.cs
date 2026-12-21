using System.Collections.Generic;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Arranges the panels around the map so the map stays the centre of attention.
    ///
    /// The place panel and the result card stand as two mirrored wings BESIDE the map (never in front of
    /// it, never between the map and the user): just outside the rim, turned in towards the user and
    /// leaning back. Under the Place panel sit the map controls and the credits footer. The timeline lies
    /// flat on the table just in front of the map's near rim. The calendar opens in the Place panel's spot
    /// and the viewfinder above the result card. The panels keep one fixed size; when the map is resized
    /// they only move, staying just outside its rim.
    ///
    /// That is the default, and it is always the same. The user can carry the left and the right group
    /// somewhere else by pinching a panel (see PanelGrab; the timeline stays put). A moved group keeps
    /// facing the user and keeps its offset from the map when the map is resized; ResetWings puts
    /// everything back.
    /// </summary>
    public class PanelLayout : MonoBehaviour
    {
        public TabletopStage stage;

        [Header("Panels")]
        public RectTransform timeline;
        public RectTransform place;
        [Tooltip("Move map and Map radius: a small panel of their own under Place.")]
        public RectTransform mapControls;
        [Tooltip("Gap between Place and the map controls, and between the controls and the credits, in metres.")]
        public float panelGap = 0.008f;
        [Tooltip("Opens in the Place panel's spot.")]
        public RectTransform calendar;
        public RectTransform result;
        [Tooltip("Opens above the result card.")]
        public RectTransform viewfinder;
        [Tooltip("The map credits: a footer under the Place panel (direct from Google), or flat on the table in front of the timeline.")]
        public Transform credits;
        public Vector2 creditsSize = new Vector2(0.36f, 0.072f);

        [Header("Placement, in metres and degrees")]
        public float tableClearance = 0.015f;   // lowest edge of the side panels above the table
        public float rimGap = 0.045f;           // free space between the map rim and a wing
        public float wingYaw = 38f;             // wings turned in towards the user
        public float wingLean = 18f;            // wings leaning back
        public float wingStart = 0.3f;          // where a wing begins, as a fraction of the radius behind the centre line
        [Tooltip("Height of the result card's own surface in panel units (its canvas is taller, for the Expand map row).")]
        public float resultBody = 625f;
        [Tooltip("Free space between the map's rim and the timeline, in metres.")]
        public float frontGap = 0.035f;
        [Tooltip("How far the timeline is raised from lying flat on the table, in degrees (0 = flat).")]
        public float timelineTilt = 0f;
        public float panelScale = 0.7f;
        public float timelineScale = 0.6f;
        public float baseLift = 0.003f;

        public const int Bottom = 0, Left = 1, Right = 2;

        float _applied = float.NaN;

        // Per group: where its main panel sits by default, and where the user has put it.
        readonly Vector3[] _anchor = new Vector3[3];
        readonly Vector3[] _offset = new Vector3[3];   // how far the user has carried the group from its default place
        readonly float[] _yaw = new float[3];
        readonly bool[] _moved = new bool[3];
        readonly List<Transform>[] _members = { new List<Transform>(), new List<Transform>(), new List<Transform>() };
        readonly List<Vector3>[] _defPos = { new List<Vector3>(), new List<Vector3>(), new List<Vector3>() };
        readonly List<Quaternion>[] _defRot = { new List<Quaternion>(), new List<Quaternion>(), new List<Quaternion>() };

        /// <summary>True once the user has moved any group away from the default layout.</summary>
        public bool AnyMoved => _moved[0] || _moved[1] || _moved[2];

        public bool Visible { get; private set; } = true;

        /// <summary>
        /// Shows or hides every panel without switching anything off, so their scripts keep running.
        /// Used while the system keyboard or the menu is open.
        /// </summary>
        public void SetVisible(bool visible)
        {
            if (Visible == visible) return;
            Visible = visible;
            foreach (var canvas in GetComponentsInChildren<Canvas>(true)) canvas.enabled = visible;
            var strip = credits != null ? credits.GetComponent<Renderer>() : null;
            if (strip == null) return;
            var mapCredits = credits.GetComponent<MapCredits>();
            strip.enabled = visible && (mapCredits == null || mapCredits.Ready);
        }

        void OnEnable()
        {
            if (stage == null) return;
            transform.SetPositionAndRotation(stage.transform.position, stage.transform.rotation);
            Apply();
        }

        void LateUpdate()
        {
            if (stage == null) return;
            transform.SetPositionAndRotation(stage.transform.position, stage.transform.rotation);
            FollowCredits();
            float s = stage.transform.localScale.x;
            if (Mathf.Approximately(s, _applied)) return;
            Apply();
        }

        Renderer _strip, _backing;

        /// <summary>The surface behind the credits shows only while the credits themselves do.</summary>
        void FollowCredits()
        {
            if (credits == null) return;
            if (_strip == null)
            {
                _strip = credits.GetComponent<Renderer>();
                Transform b = credits.Find("Backing");
                _backing = b != null ? b.GetComponent<Renderer>() : null;
            }
            if (!Visible && _strip != null && _strip.enabled) _strip.enabled = false;   // became ready while the panels are hidden
            if (_strip != null && _backing != null && _backing.enabled != _strip.enabled) _backing.enabled = _strip.enabled;
        }

        /// <summary>Lays everything out for the map's current size. Also called by the scene builder.</summary>
        public void Apply()
        {
            if (stage == null) return;
            float s = stage.transform.localScale.x;
            _applied = s;
            float R = stage.discRadius * s;
            float mm = 0.001f * panelScale;

            // The surface behind the credits, relative to the strip.
            const float BackingW = 1.08f, BackingH = 1.3f;
            bool footer = CreditsOnWing;
            float footerH = footer ? _mapCredits.directHeight * BackingH : 0f;
            float rise = footer ? footerH + panelGap : 0f;   // both wings rise by the footer, so they stay level

            // Left wing, bottom to top: credits footer, map controls, Place. The calendar opens where Place is.
            if (place != null)
            {
                Wing(-1f, R, place.sizeDelta.x * mm, out Vector3 foot, out Vector3 up, out Quaternion rot);
                Vector3 at = foot + up * rise;
                if (mapControls != null)
                {
                    float h = mapControls.sizeDelta.y * mm;
                    Set(mapControls, at + up * (h * 0.5f), rot, panelScale);
                    at += up * (h + panelGap);
                }
                Vector3 top = at + up * (place.sizeDelta.y * mm);
                Set(place, top - up * (place.sizeDelta.y * mm * 0.5f), rot, panelScale);
                if (calendar != null) Set(calendar, top - up * (calendar.sizeDelta.y * mm * 0.5f), rot, panelScale);
                if (footer)
                {
                    credits.localPosition = foot + up * (footerH * 0.5f);
                    credits.localRotation = rot;
                    credits.localScale = new Vector3(place.sizeDelta.x * mm / BackingW, _mapCredits.directHeight, 1f);
                }
            }

            // Right wing: the result card, and the viewfinder standing above it when open.
            if (result != null)
            {
                Wing(+1f, R, result.sizeDelta.x * mm, out Vector3 foot, out Vector3 up, out Quaternion rot);
                Vector3 top = foot + up * (rise + resultBody * mm);
                Set(result, top - up * (result.sizeDelta.y * mm * 0.5f), rot, panelScale);
                if (viewfinder != null) Set(viewfinder, top + up * (panelGap + viewfinder.sizeDelta.y * mm * 0.5f), rot, panelScale);
            }

            // The timeline lies on the table, its far edge just short of the map's rim.
            float tilt = timelineTilt * Mathf.Deg2Rad;
            float tDepth = timeline != null ? timeline.sizeDelta.y * 0.001f * timelineScale : 0f;
            Vector3 tBottom = new Vector3(0f, baseLift, -(R + frontGap) - tDepth * Mathf.Cos(tilt));
            StandOn(timeline, tBottom, timelineScale, 90f - timelineTilt);
            if (!footer) FlatCredits(tBottom);

            _anchor[Left] = place != null ? place.localPosition : Vector3.zero;
            _anchor[Right] = result != null ? result.localPosition : Vector3.zero;
            _anchor[Bottom] = timeline != null ? timeline.localPosition : tBottom;
            CaptureDefaults();
            ApplyOffsets();
        }

        /// <summary>
        /// One wing's frame: a panel of this width standing beside the map. It starts a little behind the
        /// map's centre line, just outside the rim, and runs outwards and towards the user, turned in and
        /// leaning back. Gives the middle of its bottom edge, its up direction and its rotation.
        /// </summary>
        void Wing(float side, float R, float width, out Vector3 foot, out Vector3 up, out Quaternion rot)
        {
            float yaw = wingYaw * Mathf.Deg2Rad, lean = wingLean * Mathf.Deg2Rad;
            Vector3 outward = new Vector3(side * Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));     // along the panel, from the map outwards
            Vector3 facing = new Vector3(-side * Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));     // towards the user, level
            Vector3 normal = facing * Mathf.Cos(lean) + Vector3.up * Mathf.Sin(lean);
            up = Vector3.up * Mathf.Cos(lean) - facing * Mathf.Sin(lean);
            rot = Quaternion.LookRotation(-normal, up);   // uGUI is read from its -Z side
            foot = new Vector3(side * (R + rimGap), tableClearance, R * wingStart) + outward * (width * 0.5f);
        }

        static void Set(RectTransform rt, Vector3 localPos, Quaternion localRot, float k)
        {
            rt.localPosition = localPos;
            rt.localRotation = localRot;
            rt.localScale = Vector3.one * (0.001f * k);
        }

        /// <summary>Places a panel so the middle of its bottom edge is at this point, leaning back by this much.</summary>
        void StandOn(RectTransform rt, Vector3 bottom, float k, float leanDeg)
        {
            if (rt == null) return;
            float lean = leanDeg * Mathf.Deg2Rad;
            Quaternion yaw = Quaternion.identity;   // square to the user
            Vector3 up = yaw * new Vector3(0f, Mathf.Cos(lean), Mathf.Sin(lean));
            Vector3 away = yaw * new Vector3(0f, -Mathf.Sin(lean), Mathf.Cos(lean));   // uGUI is read from its -Z side
            rt.localRotation = Quaternion.LookRotation(away, up);
            rt.localScale = Vector3.one * (0.001f * k);
            rt.localPosition = bottom + up * (rt.sizeDelta.y * 0.0005f * k);
        }

        MapCredits _mapCredits;

        /// <summary>Direct from Google the credits are a slim written footer; through Cesium ion they carry logos.</summary>
        bool CreditsOnWing
        {
            get
            {
                if (credits == null) return false;
                if (_mapCredits == null) _mapCredits = credits.GetComponent<MapCredits>();
                return _mapCredits != null && _mapCredits.Direct;
            }
        }

        /// <summary>Through Cesium ion the credits carry logos and lie flat on the table in front of the timeline.</summary>
        void FlatCredits(Vector3 tBottom)
        {
            if (credits == null) return;
            Vector2 size = creditsSize * panelScale;
            credits.localPosition = new Vector3(0f, baseLift, tBottom.z - 0.012f - size.y * 0.5f);
            credits.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);   // face up, text reading away from the user
            credits.localScale = new Vector3(size.x, size.y, 1f);
        }

        // ------------------------------------------------------------ moving the groups

        /// <summary>Where a group's main panel is now (layout space).</summary>
        public Vector3 Anchor(int wing) => _moved[wing] ? _anchor[wing] + _offset[wing] : _anchor[wing];

        /// <summary>
        /// A group's main panel is being dragged to this point (layout space). The group follows and turns
        /// about the vertical so that it keeps facing the user's head.
        /// </summary>
        public void MoveWing(int wing, Vector3 to, Vector3 head)
        {
            Vector3 from = Vector3.ProjectOnPlane(_anchor[wing] - head, Vector3.up);
            Vector3 now = Vector3.ProjectOnPlane(to - head, Vector3.up);
            _yaw[wing] = from.sqrMagnitude > 1e-6f && now.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(from, now, Vector3.up) : 0f;
            // Kept as an offset from the default place, so a moved group still follows the map when it is resized.
            _offset[wing] = to - _anchor[wing];
            _moved[wing] = true;
            ApplyOffsets();
        }

        /// <summary>Puts every group back where the default layout has it.</summary>
        public void ResetWings()
        {
            for (int w = 0; w < 3; w++) _moved[w] = false;
            ApplyOffsets();
        }

        void CaptureDefaults()
        {
            for (int w = 0; w < 3; w++) { _members[w].Clear(); _defPos[w].Clear(); _defRot[w].Clear(); }
            Member(Bottom, timeline);
            if (!CreditsOnWing) Member(Bottom, credits);
            Member(Left, place); Member(Left, mapControls); Member(Left, calendar);
            if (CreditsOnWing) Member(Left, credits);
            Member(Right, result); Member(Right, viewfinder);
        }

        void Member(int wing, Transform t)
        {
            if (t == null) return;
            _members[wing].Add(t);
            _defPos[wing].Add(t.localPosition);
            _defRot[wing].Add(t.localRotation);
        }

        void ApplyOffsets()
        {
            for (int w = 0; w < 3; w++)
            {
                Quaternion q = _moved[w] ? Quaternion.AngleAxis(_yaw[w], Vector3.up) : Quaternion.identity;
                for (int i = 0; i < _members[w].Count; i++)
                {
                    var t = _members[w][i];
                    if (t == null) continue;
                    t.localPosition = _moved[w] ? _anchor[w] + _offset[w] + q * (_defPos[w][i] - _anchor[w]) : _defPos[w][i];
                    t.localRotation = q * _defRot[w][i];
                }
            }
        }
    }
}
