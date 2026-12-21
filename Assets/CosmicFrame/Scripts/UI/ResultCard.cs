using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// The answer card: when the sun or moon sits behind the target, where to shoot from, and with
    /// what lens. Read top to bottom: alignment, time window, shooting position, lens, status,
    /// target height, actions. Every control stays in its place in every state; one that does not
    /// apply is shown switched off, so the card never jumps.
    /// </summary>
    public class ResultCard : MonoBehaviour
    {
        public PlanState plan;
        public AlignmentController alignment;
        public Viewfinder viewfinder;
        public PlanStore store;

        [Header("Headline")]
        public TMP_Text heading;
        public Image windowIcon;
        public TMP_Text windowText;
        [Tooltip("Quieter line under the time window: how long the alignment lasts.")]
        public TMP_Text windowSub;
        public GameObject estimatedBadge;
        public Sprite clockIcon, warningIcon, pinchIcon;

        [Header("Shooting position (shown when there is an alignment)")]
        public GameObject metricsRow;
        public TMP_Text distanceValue, altitudeValue, bearingValue;
        [Tooltip("Plain sentence shown instead of the numbers when there is nothing to measure yet.")]
        public TMP_Text message;

        [Header("Lens and status")]
        public TMP_Text lens, lensSub;
        [Tooltip("Up to three short lines: what the held spot is doing, or what to check on site.")]
        public TMP_Text status;

        [Header("Target height")]
        public TMP_Text heightCaption, heightValue;
        public Button heightDown5, heightDown1, heightUp1, heightUp5;

        [Header("Actions")]
        public Button holdButton;
        public TMP_Text holdLabel;
        public Image holdIcon;
        [Tooltip("Tinted fill and cyan outline shown while the spot is held.")]
        public GameObject holdOn;
        public Sprite pinIcon, checkIcon;
        public Button viewButton;
        public TMP_Text viewLabel;
        public Button saveButton;
        public TMP_Text saveLabel;
        public Image saveIcon;
        public Sprite saveSprite;
        public Button clearButton, expandButton;

        [Header("Card size (panel units)")]
        [Tooltip("Everything shown once a target is picked.")]
        public GameObject targetGroup;
        [Tooltip("The short card shown before a target is picked.")]
        public GameObject noTargetGroup;
        public RectTransform background;
        public float fullHeight, noTargetHeight, expandedHeight;

        public Color amber = new Color(1f, 0.71f, 0.33f), secondary = new Color(0.78f, 0.83f, 0.89f), danger = new Color(0.95f, 0.55f, 0.55f);

        void Awake()
        {
            expandButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); alignment.ExpandToFit(); });
            clearButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); alignment.ClearTarget(); });
            heightDown5.onClick.AddListener(() => Nudge(-5f));
            heightDown1.onClick.AddListener(() => Nudge(-1f));
            heightUp1.onClick.AddListener(() => Nudge(1f));
            heightUp5.onClick.AddListener(() => Nudge(5f));
            if (viewButton != null) viewButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); if (viewfinder != null) viewfinder.Toggle(); });
            if (holdButton != null) holdButton.onClick.AddListener(() => { Sfx.Play(SfxId.Select); alignment.ToggleHold(); });
            if (saveButton != null) saveButton.onClick.AddListener(() => { if (store != null && store.SaveCurrent()) Sfx.Play(SfxId.Select); });
        }

        void OnEnable()
        {
            alignment.Updated += Refresh;
            if (viewfinder != null) viewfinder.Changed += Refresh;
            if (store != null) store.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            alignment.Updated -= Refresh;
            if (viewfinder != null) viewfinder.Changed -= Refresh;
            if (store != null) store.Changed -= Refresh;
        }

        void Nudge(float metres)
        {
            Sfx.Play(SfxId.Tap);
            alignment.NudgeTargetHeight(metres);
        }

        void Refresh()
        {
            string bodyName = alignment.body == SkyBody.Sun ? "Sun" : "Moon";
            AlignmentResult r = alignment.Result;
            bool has = alignment.HasTarget, held = alignment.SpotHeld;
            bool aligned = has && r.Valid;

            Controls(has, held, aligned);
            Ui.Show(targetGroup, has);
            Ui.Show(noTargetGroup, !has);

            if (!has)
            {
                heading.text = "Pick a target";
                Headline(pinchIcon, secondary, "Pinch a building on the map", false);
                Explain("Select a landmark first. The beam then shows where to stand so the " + bodyName.ToLowerInvariant() + " sits behind it.");
                Ui.Show(expandButton.gameObject, false);
                Size(noTargetHeight);
                return;
            }

            heading.text = bodyName + " behind target";
            if (!r.Valid)
            {
                Headline(warningIcon, danger, "No alignment at this time", false);
                Explain(r.BodyAltitudeDeg < 0.3
                    ? bodyName + " is below the horizon (" + r.BodyAltitudeDeg.ToString("F1") + "°). Scrub the time."
                    : "Target is at or below eye level. Pick a higher point.");
                Ui.Show(expandButton.gameObject, false);
                Size(fullHeight);
                return;
            }

            Ui.Show(metricsRow, true);
            message.text = "";
            distanceValue.text = Distance(r.DistanceM);
            altitudeValue.text = r.BodyAltitudeDeg.ToString("F1") + "°";
            bearingValue.text = r.BodyAzimuthDeg.ToString("F0") + "°";

            float f = r.SuggestedFocalMm;
            lens.text = windowSub != null ? Round(f * 0.75f) + "–" + Round(f * 1.15f) + " mm"
                                          : "Suggested lens: " + Round(f * 0.75f) + "–" + Round(f * 1.15f) + " mm";
            lensSub.text = "Full-frame equivalent";

            bool outside = alignment.StandOutsideDisc;
            string window = Ui.ClockSeconds(r.WindowStartMinute) + " – " + Ui.ClockSeconds(r.WindowEndMinute);
            float seconds = Mathf.Max(0f, (r.WindowEndMinute - r.WindowStartMinute) * 60f);
            _windowNote = "Alignment window · " + (seconds >= 60f ? Mathf.FloorToInt(seconds / 60f) + " min " : "") + Mathf.RoundToInt(seconds % 60f) + " sec";
            if (!held)
            {
                Headline(clockIcon, amber, window, true);
                bool warn = outside || alignment.ViewBlocked;
                Status(SiteNote(outside, false), warn ? amber : secondary);
            }
            else
            {
                if (alignment.HeldLinesUp) Headline(clockIcon, amber, window, true);
                else Headline(warningIcon, danger, "No alignment this date", false);
                string note = outside || alignment.ViewBlocked ? "\n" + SiteNote(outside, true) : "";
                Status(HeldStatus(bodyName, r) + note, heading.color);
            }
            bool expand = outside && plan.radiusM < 2999f;
            Ui.Show(expandButton.gameObject, expand);
            Size(expand ? expandedHeight : fullHeight);
        }

        string _windowNote = "";

        /// <summary>The card's background grows or shrinks to what it shows; its top edge stays put.</summary>
        void Size(float height)
        {
            if (background == null || height <= 0f) return;
            background.sizeDelta = new Vector2(background.sizeDelta.x, height);
        }

        /// <summary>What the map says about standing on the spot: outside the map, inside a building, blocked, or clear.</summary>
        string SiteNote(bool outside, bool brief)
        {
            if (outside) return "Viewpoint is outside the map.";
            if (alignment.StandUnderRoof)
                return brief ? "The spot is inside a building or under trees." : "This spot is inside a building or under trees. Stand beside it, or try another time.";
            if (alignment.ViewBlocked)
                return brief ? "View blocked " + Distance(alignment.BlockedAtM) + " ahead."
                             : "View blocked " + Distance(alignment.BlockedAtM) + " ahead. Try another time.";
            return "Line of sight is clear on the map. Check on site.";
        }

        /// <summary>What a photographer who stays on the held spot sees now, and when the shot comes.</summary>
        string HeldStatus(string bodyName, AlignmentResult r)
        {
            float now = plan.minuteOfDay;
            float radius = (float)r.BodyDiameterDeg * 0.5f;
            string first;
            if (r.BodyAltitudeDeg < 0.0) first = "Spot held · " + bodyName + " is below the horizon now.";
            else if (alignment.OffDeg <= radius) first = "Spot held · " + bodyName + " is behind the target now.";
            else first = "Spot held · " + bodyName + " is " + Degrees(alignment.OffDeg) + " off now.";

            string second;
            if (!alignment.HeldLinesUp)
                second = "Closest: " + Degrees(alignment.HeldBestDeg) + " at " + Ui.Clock(alignment.HeldBestMinute) + ".";
            else if (now < r.WindowStartMinute)
                second = "Lines up in " + Ui.Span(r.WindowStartMinute - now) + ".";
            else if (now > r.WindowEndMinute)
                second = "Lined up " + Ui.Span(now - r.WindowEndMinute) + " ago.";
            else
                second = "Inside the window above.";
            return first + "\n" + second;
        }

        /// <summary>Switches every control to what the current state allows. Nothing is hidden except Expand map.</summary>
        void Controls(bool has, bool held, bool aligned)
        {
            heightCaption.text = held ? "Target height (locked)" : "Target height above ground";
            heightValue.text = has ? alignment.TargetHeightAboveGroundM.ToString("F0") + " m" : "–";
            bool nudge = has && !held;
            Ui.SetEnabled(heightDown5, nudge);
            Ui.SetEnabled(heightDown1, nudge);
            Ui.SetEnabled(heightUp1, nudge);
            Ui.SetEnabled(heightUp5, nudge);

            if (holdButton != null)
            {
                Ui.SetEnabled(holdButton, held || aligned);
                if (holdLabel != null) holdLabel.text = held ? "Release spot" : "Hold spot";
                if (holdIcon != null) holdIcon.sprite = held ? checkIcon : pinIcon;
                Ui.Show(holdOn, held);
            }
            if (viewButton != null)
            {
                bool open = viewfinder != null && viewfinder.IsOpen;
                Ui.SetEnabled(viewButton, viewfinder != null && (open || aligned));
                if (viewLabel != null) viewLabel.text = open ? "Hide" : "View";
            }
            if (saveButton != null)
            {
                bool saved = has && store != null && store.CurrentIsSaved;
                Ui.SetEnabled(saveButton, has && store != null && !saved);
                if (saveLabel != null) saveLabel.text = saved ? "Saved" : "Save";
                if (saveIcon != null) saveIcon.sprite = saved ? checkIcon : saveSprite;
            }
            Ui.SetEnabled(clearButton, has);
        }

        /// <summary>States with nothing to measure: one sentence in place of the numbers.</summary>
        void Explain(string text)
        {
            Ui.Show(metricsRow, false);
            message.text = text;
            lens.text = "";
            lensSub.text = "";
            Status("", secondary);
        }

        void Headline(Sprite icon, Color color, string text, bool estimated)
        {
            if (windowIcon != null)
            {
                windowIcon.sprite = icon;
                windowIcon.color = color;
            }
            windowText.color = color;
            windowText.text = text;
            if (windowSub != null) windowSub.text = estimated ? _windowNote : "";
            Ui.Show(estimatedBadge, estimated);
        }

        void Status(string text, Color color)
        {
            status.text = text;
            status.color = color;
        }

        static string Degrees(float deg) => (deg < 10f ? deg.ToString("F1") : deg.ToString("F0")) + "°";

        static string Distance(float metres) => metres >= 1000f ? (metres / 1000f).ToString("F2") + " km" : metres.ToString("F0") + " m";

        static int Round(float mm) => mm >= 200f ? Mathf.RoundToInt(mm / 50f) * 50 : Mathf.RoundToInt(mm / 5f) * 5;
    }
}
