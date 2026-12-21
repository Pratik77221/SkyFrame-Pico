using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// The first-run walkthrough. It follows Meta's onboarding guidance for hands: one short step at a
    /// time, each one done for real on the live app (learn by doing), very little text, the user sets the
    /// pace (every step can be skipped, and so can the whole guide), and it can be replayed from the menu.
    ///
    /// Every step shows where to act, not only what to do: a pulsing outline on the exact control (not
    /// the whole panel), a ring on the map's rim for resizing, and a marker on a tall building for picking.
    /// </summary>
    public class Walkthrough : MonoBehaviour
    {
        public enum Step { Welcome, Place, Radius, Resize, Target, Height, Time, Date, Body, Hold, Save, View, Move, Menu, Done }

        /// <summary>What a step points at on the panels: the outline wraps all of these together.</summary>
        [Serializable]
        public class Pointer
        {
            public RectTransform[] rects;
        }

        public PlanState plan;
        public AlignmentController alignment;
        public TabletopStage stage;
        public SkyDome dome;
        public HandMenu menu;
        public Viewfinder viewfinder;
        public DiscScaler scaler;
        public PanelLayout layout;
        public MapSurface surface;
        public MapRoot map;
        public PlanStore store;
        public DatePicker calendar;

        [Header("Card")]
        public GameObject card;
        public TMP_Text counter, title, body;
        public Image icon;
        [Tooltip("One icon per step, in step order.")]
        public Sprite[] icons;
        public Sprite doneIcon;
        public Button nextButton, skipButton;
        public TMP_Text nextLabel;
        public Image[] dots;
        public Color dotOn = Color.cyan, dotOff = Color.gray, doneInk = Color.cyan;
        [Tooltip("The card hangs at eye level, this far below the eyes, in metres.")]
        public float eyeDrop = 0.04f;
        [Tooltip("The card never comes lower than this above the table, so it does not cover the map.")]
        public float minAboveTable = 0.32f;

        [Header("Outline around the control to use")]
        public RectTransform highlight;
        public Graphic highlightGraphic;
        [Tooltip("One per step, in step order. Empty = that step points at something on the map instead, or at nothing.")]
        public Pointer[] pointers;
        [Tooltip("Room between the control and its outline, in panel units (mm).")]
        public float outlinePadding = 10f;

        [Header("Pointers on the map")]
        [Tooltip("Ring on the map's rim for the resize step. Drawn in the stage's own space; this script keeps it on the stage.")]
        public LineRenderer rimRing;
        [Tooltip("Marker over a tall building for the pick step.")]
        public Transform spot;
        public Color pointerInk = new Color(1f, 0.776f, 0.36f);

        // One per step, in step order. Every feature of the app has its own step.
        static readonly string[] Titles =
        {
            "Welcome to SkyFrame", "Choose a place", "Set the map area", "Resize the map", "Pick your subject",
            "Fine-tune the aim", "Move through the day", "Pick a date", "Sun or Moon", "Hold your spot",
            "Save the plan", "See the shot", "Move a panel", "Your menu", "You are set"
        };
        static readonly string[] Bodies =
        {
            "Find where to stand for a sun or moon photo.\nPut your controllers down. Your hands do everything.",
            "Tap a landmark, or search for any place.",
            "Map radius shows more or less of the city: tap + or -.\nMove map puts the map somewhere else on your table.",
            "Pinch the map's rim with both hands.\nPull them apart or push them together.",
            "Bring your thumb and index finger to a building\non the map and pinch it.",
            "The +1 m, +5 m, -1 m and -5 m buttons move your target\npoint up or down the building, e.g. to the tip of a tower.",
            "Drag the slider: the standing spot moves with the sun.",
            "Tap the date to open the calendar.\nFull and new moons are marked on it.",
            "Switch between the Sun and the Moon\nat the top of the result card.",
            "Hold spot fixes where you stand.\nThen change the time to see when it lines up from there.",
            "Save keeps this plan.\nFind it again under Saved plans on the Place panel.",
            "The figure on the map is where to stand.\nTap View: the photo preview opens above this card.",
            "Reach out, pinch a side panel and carry it anywhere.\nReset layout in the menu puts everything back.",
            "Turn your left palm to your face and pinch, or tap the gear.\nSound, music and this guide are in there.",
            "That is everything. Replay this guide any time from the menu."
        };
        const string PickFirst = "This step needs a subject.\nFirst pinch a building on the map with your fingers.";

        /// <summary>Steps that act on a picked building: without one, the guide asks for it first.</summary>
        static bool NeedsTarget(Step s) => s == Step.Height || s == Step.Hold || s == Step.Save || s == Step.View;

        public bool Running { get; private set; }
        public Step Current { get; private set; }
        /// <summary>True for the short moment a finished step shows its tick before the next one appears.</summary>
        public bool Confirming { get; private set; }
        /// <summary>Where this step is pointing now (world space), if it points at anything.</summary>
        public bool Pointing { get; private set; }
        public Vector3 PointAt { get; private set; }

        double _lat, _lon;
        float _minute, _scale, _cardY;
        bool _cardYKnown;
        int _day, _menuOpens;
        bool _hadTarget, _picked, _viewWasOpen, _autoStarted, _grabSeen;
        float _radius;
        int _nudges;
        SkyBody _body;
        bool _wasHeld, _wasSaved, _calendarWasOpen, _waitingForTarget;
        Coroutine _advance;

        // The tall building the pick step points at, in the map's own space.
        bool _spotKnown;
        Vector3 _spotLocal;
        float _nextSpotSearch;

        void Awake()
        {
            if (nextButton != null) nextButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Next(); });
            if (skipButton != null) skipButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Finish(); });
            Show(false);
        }

        void OnEnable()
        {
            if (alignment != null) alignment.TargetPicked += OnPicked;
            PanelGrab.Carried += OnCarried;
            // The panels only wake once the map has been placed, so this is the right moment for a first run.
            if (!AppSettings.TutorialDone && !_autoStarted)
            {
                _autoStarted = true;
                StartCoroutine(BeginSoon());
            }
        }

        void OnDisable()
        {
            if (alignment != null) alignment.TargetPicked -= OnPicked;
            PanelGrab.Carried -= OnCarried;
            _advance = null;
            Confirming = false;
            HidePointers();
        }

        IEnumerator BeginSoon()
        {
            yield return new WaitForSecondsRealtime(1.2f);
            if (!Running && !AppSettings.TutorialDone) Begin();
        }

        void OnPicked() => _picked = true;
        void OnCarried() => _grabSeen = true;

        /// <summary>Starts the walkthrough from the first step. Also the menu's "Replay guide".</summary>
        public void Begin()
        {
            Running = true;
            _cardYKnown = false;
            Enter(Step.Welcome);
            Show(true);
        }

        /// <summary>Ends the walkthrough and remembers that it has been seen.</summary>
        public void Finish()
        {
            Running = false;
            Confirming = false;
            if (_advance != null) StopCoroutine(_advance);
            _advance = null;
            AppSettings.TutorialDone = true;
            Show(false);
        }

        /// <summary>The card's button: moves on without waiting for the action (the user sets the pace).</summary>
        public void Next()
        {
            if (!Running) return;
            if (_advance != null) StopCoroutine(_advance);
            _advance = null;
            Confirming = false;
            if (Current == Step.Done) Finish();
            else Enter(Current + 1);
        }

        void Enter(Step step)
        {
            Current = step;
            int i = (int)step;
            if (plan != null)
            {
                _lat = plan.latitude; _lon = plan.longitude;
                _minute = plan.minuteOfDay; _day = plan.DayKey;
            }
            _scale = stage != null ? stage.transform.localScale.x : 1f;
            _hadTarget = alignment != null && alignment.HasTarget;
            _picked = false;
            _viewWasOpen = ViewOpen;
            _menuOpens = menu != null ? menu.OpenCount : 0;
            _grabSeen = false;
            _spotKnown = false;
            _nextSpotSearch = 0f;
            _waitingForTarget = false;
            Baseline();

            if (title != null) { title.text = Titles[i]; title.color = Color.white; }
            if (body != null) body.text = Bodies[i];
            if (counter != null) counter.text = step == Step.Welcome || step == Step.Done ? "" : "Step " + i + " of " + ((int)Step.Done - 1);
            if (icon != null)
            {
                Sprite s = icons != null && i < icons.Length ? icons[i] : null;
                icon.sprite = s;
                icon.enabled = s != null;
                icon.color = Color.white;
            }
            if (nextLabel != null) nextLabel.text = step == Step.Welcome ? "Start" : step == Step.Done ? "Done" : "Skip step";
            if (skipButton != null) skipButton.gameObject.SetActive(step != Step.Done);
            if (dots != null)
                for (int d = 0; d < dots.Length; d++)
                    if (dots[d] != null) dots[d].color = d < i ? dotOn : dotOff;
            Point();
        }

        bool ViewOpen => viewfinder != null && viewfinder.window != null && viewfinder.window.activeInHierarchy;

        /// <summary>What the app looks like now, so a step can tell when its action has really been done.</summary>
        void Baseline()
        {
            _radius = plan != null ? plan.radiusM : 0f;
            _body = alignment != null ? alignment.body : SkyBody.Sun;
            _nudges = alignment != null ? alignment.HeightNudges : 0;
            _wasHeld = alignment != null && alignment.SpotHeld;
            _wasSaved = store != null && store.CurrentIsSaved;
            _calendarWasOpen = calendar != null && calendar.IsOpen;
        }

        void Update()
        {
            if (!Running || Confirming || _waitingForTarget) return;
            bool done = false;
            switch (Current)
            {
                case Step.Radius:
                    done = plan != null && Mathf.Abs(plan.radiusM - _radius) > 1f;
                    break;
                case Step.Height:
                    // Only a real tap on Raise / Lower counts: the measured height also shifts as map detail loads.
                    done = alignment != null && alignment.HasTarget && alignment.HeightNudges != _nudges;
                    break;
                case Step.Date:
                    done = plan != null && plan.DayKey != _day;
                    if (calendar != null)
                    {
                        if (calendar.IsOpen && !_calendarWasOpen) done = true;
                        if (!calendar.IsOpen) _calendarWasOpen = false;
                    }
                    break;
                case Step.Body:
                    done = alignment != null && alignment.body != _body;
                    break;
                case Step.Hold:
                    done = alignment != null && alignment.SpotHeld && !_wasHeld;
                    if (alignment != null && !alignment.SpotHeld) _wasHeld = false;
                    break;
                case Step.Save:
                    done = store != null && store.CurrentIsSaved && !_wasSaved;
                    if (store != null && !store.CurrentIsSaved) _wasSaved = false;
                    break;
                case Step.Place:
                    done = plan != null && (plan.latitude != _lat || plan.longitude != _lon);
                    break;
                case Step.Resize:
                    // Done once the map has really changed size and the rim has been let go.
                    done = stage != null && Mathf.Abs(stage.transform.localScale.x - _scale) > 0.04f * _scale
                        && (scaler == null || !scaler.Scaling);
                    break;
                case Step.Target:
                    done = _picked || (!_hadTarget && alignment != null && alignment.HasTarget);
                    break;
                case Step.Time:
                    done = plan != null && Mathf.Abs(plan.minuteOfDay - _minute) >= 20f;
                    break;
                case Step.View:
                    done = !_viewWasOpen && ViewOpen;
                    if (!ViewOpen) _viewWasOpen = false;
                    break;
                case Step.Move:
                    // Done once a panel has been pinched, carried and let go.
                    done = _grabSeen;
                    break;
                case Step.Menu:
                    done = menu != null && menu.OpenCount > _menuOpens;
                    break;
            }
            if (done) _advance = StartCoroutine(Confirm());
        }

        /// <summary>A step done for real gets a tick and a moment to register before the next one appears.</summary>
        IEnumerator Confirm()
        {
            Confirming = true;
            if (title != null) title.color = doneInk;
            if (icon != null && doneIcon != null) { icon.sprite = doneIcon; icon.enabled = true; icon.color = doneInk; }
            if (nextLabel != null) nextLabel.text = "Next";
            HidePointers();
            Sfx.Play(SfxId.Select);
            float wait = 1.1f;
            while (wait > 0f)
            {
                wait -= Time.unscaledDeltaTime;
                yield return null;
            }
            Confirming = false;
            _advance = null;
            Enter(Current + 1);
        }

        void LateUpdate()
        {
            if (!Running) return;
            PlaceCard();
            Point();
        }

        /// <summary>
        /// The card hangs over the middle of the map at the user's own eye level, upright and turned squarely
        /// to them (no tilt), so it is read straight on. It follows a change of posture slowly and ignores
        /// small head movements, so it never bobs.
        /// </summary>
        void PlaceCard()
        {
            if (card == null || stage == null) return;
            var cam = Camera.main;
            Vector3 centre = stage.transform.position;
            float floor = centre.y + minAboveTable;
            float want = cam != null ? Mathf.Max(floor, cam.transform.position.y - eyeDrop) : floor + 0.2f;
            if (!_cardYKnown)
            {
                _cardY = want;
                _cardYKnown = true;
            }
            else if (Mathf.Abs(want - _cardY) > 0.05f)
                _cardY = Mathf.Lerp(_cardY, want, 1f - Mathf.Exp(-2f * Time.unscaledDeltaTime));
            card.transform.position = new Vector3(centre.x, _cardY, centre.z);
            if (cam == null) return;
            Vector3 away = Vector3.ProjectOnPlane(card.transform.position - cam.transform.position, Vector3.up);
            if (away.sqrMagnitude > 1e-6f) card.transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }

        // ------------------------------------------------------------ pointing

        float Pulse => 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);

        /// <summary>Shows where this step's action is: an outline on a control, or a mark on the map, and the line to it.</summary>
        void Point()
        {
            bool active = Running && !Confirming && card != null && card.activeInHierarchy;
            Vector3 at = default;
            bool has = false;
            bool outlined = false, ring = false, marked = false;
            // A step about the picked building, with no building picked: ask for one first, and mark one.
            bool waiting = Running && NeedsTarget(Current) && alignment != null && !alignment.HasTarget;
            if (waiting != _waitingForTarget)
            {
                _waitingForTarget = waiting;
                if (body != null && !Confirming) body.text = waiting ? PickFirst : Bodies[(int)Current];
                if (!waiting) Baseline();
            }
            if (active && waiting)
            {
                marked = BuildingMark(out at);
                has = marked;
            }
            else if (active)
            {
                outlined = OutlineControl(out at);
                has = outlined;
                if (!has && Current == Step.Resize) { ring = RimRing(out at); has = ring; }
                if (!has && Current == Step.Target) { marked = BuildingMark(out at); has = marked; }
            }
            Toggle(highlight != null ? highlight.gameObject : null, outlined);
            Toggle(rimRing != null ? rimRing.gameObject : null, ring);
            Toggle(spot != null ? spot.gameObject : null, marked);
            Pointing = has;
            if (has) PointAt = at;
        }

        static void Toggle(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        void HidePointers()
        {
            Toggle(highlight != null ? highlight.gameObject : null, false);
            Toggle(rimRing != null ? rimRing.gameObject : null, false);
            Toggle(spot != null ? spot.gameObject : null, false);
            Pointing = false;
        }

        /// <summary>A pulsing outline that wraps exactly the control (or controls) this step is about.</summary>
        bool OutlineControl(out Vector3 at)
        {
            at = default;
            if (highlight == null) return false;
            int i = (int)Current;
            Pointer p = pointers != null && i < pointers.Length ? pointers[i] : null;
            if (p == null || p.rects == null || p.rects.Length == 0) return false;

            // The union of the controls, measured on their own panel.
            Transform frame = null;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            var corners = _corners;
            foreach (var r in p.rects)
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (frame == null)
                {
                    var canvas = r.GetComponentInParent<Canvas>();
                    if (canvas == null || !canvas.enabled) continue;
                    frame = canvas.transform;
                }
                r.GetWorldCorners(corners);
                for (int c = 0; c < 4; c++)
                {
                    Vector3 l = frame.InverseTransformPoint(corners[c]);
                    min = Vector2.Min(min, l);
                    max = Vector2.Max(max, l);
                }
            }
            if (frame == null) return false;

            Vector2 mid = (min + max) * 0.5f, size = max - min;
            Vector3 centre = frame.TransformPoint(new Vector3(mid.x, mid.y, 0f));
            highlight.SetPositionAndRotation(centre - frame.forward * 0.003f, frame.rotation);
            highlight.localScale = frame.lossyScale;
            highlight.sizeDelta = size + Vector2.one * (outlinePadding * 2f);
            if (highlightGraphic != null)
            {
                Color c = highlightGraphic.color;
                c.a = Mathf.Lerp(0.45f, 1f, Pulse);
                highlightGraphic.color = c;
            }

            at = centre;
            return true;
        }

        readonly Vector3[] _corners = new Vector3[4];

        /// <summary>The resize step: a ring pulsing on the map's rim, where the hands go.</summary>
        bool RimRing(out Vector3 at)
        {
            at = default;
            if (rimRing == null || stage == null) return false;
            Transform s = stage.transform;
            rimRing.transform.SetPositionAndRotation(s.position, s.rotation);
            rimRing.transform.localScale = s.lossyScale;
            float k = Pulse;
            rimRing.widthMultiplier = Mathf.Lerp(0.004f, 0.009f, k);
            Color c = pointerInk; c.a = Mathf.Lerp(0.55f, 1f, k);
            rimRing.startColor = rimRing.endColor = c;
            // Reported as the rim point on the user's side.
            var cam = Camera.main;
            Vector3 toUser = cam != null ? Vector3.ProjectOnPlane(cam.transform.position - s.position, s.up) : -s.forward;
            if (toUser.sqrMagnitude < 1e-6f) toUser = -s.forward;
            at = s.position + toUser.normalized * (stage.discRadius * s.lossyScale.x) + s.up * 0.004f;
            return true;
        }

        /// <summary>The pick step: a marker over the tallest building near the middle of the map.</summary>
        bool BuildingMark(out Vector3 at)
        {
            at = default;
            if (spot == null || map == null) return false;
            if (!_spotKnown && Time.unscaledTime >= _nextSpotSearch)
            {
                _nextSpotSearch = Time.unscaledTime + 1.5f;   // the map may still be loading: look again shortly
                _spotKnown = FindTallest(out _spotLocal);
            }
            if (!_spotKnown) return false;
            Vector3 top = map.transform.TransformPoint(_spotLocal);
            Vector3 up = stage != null ? stage.transform.up : Vector3.up;
            spot.position = top + up * 0.012f;
            spot.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.25f, Pulse);
            at = spot.position;
            return true;
        }

        /// <summary>Samples the map around its centre and keeps the highest point: something worth aiming at.</summary>
        bool FindTallest(out Vector3 mapLocal)
        {
            mapLocal = default;
            if (surface == null || map == null || plan == null) return false;
            float reach = Mathf.Clamp(plan.radiusM * 0.45f, 60f, 600f), step = reach / 5f;
            float best = float.MinValue;
            Transform m = map.transform;
            for (float x = -reach; x <= reach + 0.01f; x += step)
                for (float z = -reach; z <= reach + 0.01f; z += step)
                    if (surface.Raycast(new Ray(m.TransformPoint(new Vector3(x, 2000f, z)), -m.up), out var hit, 5f))
                    {
                        Vector3 l = m.InverseTransformPoint(hit.Point);
                        if (l.y > best) { best = l.y; mapLocal = l; }
                    }
            return best > float.MinValue;
        }

        void Show(bool on)
        {
            if (card != null && card.activeSelf != on) card.SetActive(on);
            if (!on) HidePointers();
        }
    }
}
