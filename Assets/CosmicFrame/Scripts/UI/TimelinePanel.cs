using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>The time scrubber in front of the user: time of day, date, and one-minute nudges.</summary>
    public class TimelinePanel : MonoBehaviour
    {
        public PlanState plan;
        public AlignmentController alignment;
        public TMP_Text timeText;
        public TMP_Text dateText;
        public TMP_Text utcText;
        public Slider slider;
        public Button minusButton, plusButton, prevDayButton, nextDayButton;
        [Tooltip("Amber badge on the track marking the alignment window.")]
        public RectTransform windowBadge;
        public RectTransform track;

        void Awake()
        {
            slider.minValue = 0f;
            slider.maxValue = 1439f;
            slider.onValueChanged.AddListener(v => plan.SetMinuteOfDay(v));
            minusButton.onClick.AddListener(() => Step(-1f));
            plusButton.onClick.AddListener(() => Step(1f));
            prevDayButton.onClick.AddListener(() => Day(-1));
            nextDayButton.onClick.AddListener(() => Day(1));
        }

        void OnEnable()
        {
            plan.Changed += Refresh;
            if (alignment != null) alignment.Updated += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            plan.Changed -= Refresh;
            if (alignment != null) alignment.Updated -= Refresh;
        }

        void Step(float minutes)
        {
            Sfx.Play(SfxId.Tap);
            plan.StepMinutes(minutes);
        }

        void Day(int days)
        {
            Sfx.Play(SfxId.Tap);
            plan.AddDays(days);
        }

        void Refresh()
        {
            slider.SetValueWithoutNotify(plan.minuteOfDay);
            var t = plan.LocalTime;
            timeText.text = t.ToString("HH:mm", CultureInfo.InvariantCulture);
            dateText.text = t.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture);
            if (utcText != null) utcText.text = UtcLabel(plan.utcOffsetHours);

            bool show = alignment != null && alignment.HasWindow;
            if (windowBadge.gameObject.activeSelf != show) windowBadge.gameObject.SetActive(show);
            if (show)
            {
                float mid = (alignment.Result.WindowStartMinute + alignment.Result.WindowEndMinute) * 0.5f;
                var p = windowBadge.anchoredPosition;
                p.x = track.rect.width * Mathf.Clamp01(mid / 1440f);
                windowBadge.anchoredPosition = p;
            }
        }

        public static string UtcLabel(float offsetHours)
        {
            int minutes = Mathf.RoundToInt(Mathf.Abs(offsetHours) * 60f);
            return $"UTC{(offsetHours < 0 ? "-" : "+")}{minutes / 60}:{minutes % 60:00}";
        }
    }
}
