using System;
using System.Globalization;
using CosmicFrame.Astro;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// A month calendar for jumping to any date. Opened from the date on the timeline; it stands on top
    /// of the Place panel. Picking a day changes the plan at once, so the sky and the shadows follow
    /// while the calendar stays open. Full-moon and new-moon days are marked.
    /// </summary>
    public class DatePicker : MonoBehaviour
    {
        public PlanState plan;
        [Tooltip("The calendar panel. It is switched off while closed.")]
        public GameObject window;
        [Tooltip("The date on the timeline, which opens and closes the calendar.")]
        public Button openButton;
        [Tooltip("Outline shown on the date button while the calendar is open.")]
        public GameObject openMark;
        [Tooltip("Panels the calendar opens in place of (Place and the map controls under it); hidden while it is open.")]
        public GameObject[] hideWhileOpen;
        [Tooltip("Closed when the calendar opens, since it opens in the same spot.")]
        public HandMenu menu;

        [Header("Header")]
        public TMP_Text monthLabel;
        public Button prevButton, nextButton;
        public TMP_Text prevLabel, nextLabel;

        [Header("Days: six weeks of seven, Monday first")]
        public Button[] dayButtons;
        public TMP_Text[] dayLabels;
        public GameObject[] daySelected;
        public GameObject[] dayToday;
        public Image[] dayMoon;
        public Sprite fullMoonSprite, newMoonSprite;
        public Color dayInk = new Color(0.95f, 0.96f, 0.99f), selectedInk = new Color(0.06f, 0.11f, 0.19f);
        public Color fullMoonColor = new Color(0.81f, 0.87f, 0.95f), newMoonColor = new Color(0.51f, 0.58f, 0.68f);

        [Header("Footer")]
        public Button todayButton, doneButton;

        public bool IsOpen { get; private set; }
        public int ViewYear => _viewYear;
        public int ViewMonth => _viewMonth;

        int _viewYear, _viewMonth;
        int _planYear, _planMonth;
        int _phaseKey = int.MinValue;
        readonly int[] _phase = new int[32];   // per day of the shown month: 0 none, 1 full, 2 new

        void Awake()
        {
            if (openButton != null) openButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Toggle(); });
            if (prevButton != null) prevButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Browse(-1); });
            if (nextButton != null) nextButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Browse(1); });
            if (todayButton != null) todayButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Today(); });
            if (doneButton != null) doneButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); });
            if (dayButtons != null)
                for (int i = 0; i < dayButtons.Length; i++)
                {
                    int cell = i;
                    if (dayButtons[i] != null) dayButtons[i].onClick.AddListener(() => Pick(cell));
                }
            if (window != null) window.SetActive(false);
            Ui.Show(openMark, false);
        }

        void OnEnable()
        {
            if (plan != null) plan.Changed += OnPlan;
        }

        void OnDisable()
        {
            if (plan != null) plan.Changed -= OnPlan;
        }

        void OnPlan()
        {
            if (!IsOpen) return;
            // The date was changed some other way (the day buttons, midnight, a saved plan): show its month.
            if (plan.year != _planYear || plan.month != _planMonth) ShowMonthOfPlan();
            Refresh();
        }

        public void Toggle()
        {
            if (IsOpen) Close(); else Open();
        }

        public void Open()
        {
            if (IsOpen || plan == null) return;
            IsOpen = true;
            // The menu uses the same spot; closing it first also puts the Place panel back, which is hidden again below.
            if (menu != null && menu.IsOpen) menu.Close();
            ShowMonthOfPlan();
            Hide(false);
            if (window != null) window.SetActive(true);
            Ui.Show(openMark, true);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (window != null) window.SetActive(false);
            Ui.Show(openMark, false);
            Hide(true);
        }

        void Hide(bool show)
        {
            if (hideWhileOpen == null) return;
            foreach (var g in hideWhileOpen) Ui.Show(g, show);
        }

        void ShowMonthOfPlan()
        {
            _viewYear = _planYear = plan.year;
            _viewMonth = _planMonth = plan.month;
        }

        /// <summary>Shows another month. The plan's date does not change until a day is picked.</summary>
        public void Browse(int months)
        {
            var d = new DateTime(Mathf.Clamp(_viewYear, 1901, 2199), _viewMonth, 1).AddMonths(months);
            if (d.Year < 1901 || d.Year > 2199) return;
            _viewYear = d.Year;
            _viewMonth = d.Month;
            Refresh();
        }

        public void Today()
        {
            DateTime today = plan.TodayAtPlace;
            _viewYear = today.Year;
            _viewMonth = today.Month;
            plan.SetDate(today.Year, today.Month, today.Day);
            Refresh();
        }

        void Pick(int cell)
        {
            int day = cell - FirstCell() + 1;
            if (day < 1 || day > DateTime.DaysInMonth(_viewYear, _viewMonth)) return;
            Sfx.Play(SfxId.Tap);
            _planYear = _viewYear;
            _planMonth = _viewMonth;
            plan.SetDate(_viewYear, _viewMonth, day);
        }

        /// <summary>Which cell of the grid holds the first of the month (Monday is column 0).</summary>
        int FirstCell() => ((int)new DateTime(_viewYear, _viewMonth, 1).DayOfWeek + 6) % 7;

        void Refresh()
        {
            if (!IsOpen || dayButtons == null) return;
            var first = new DateTime(_viewYear, _viewMonth, 1);
            if (monthLabel != null) monthLabel.text = first.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            if (prevLabel != null) prevLabel.text = first.AddMonths(-1).ToString("MMM", CultureInfo.InvariantCulture);
            if (nextLabel != null) nextLabel.text = first.AddMonths(1).ToString("MMM", CultureInfo.InvariantCulture);

            ComputePhases();
            int offset = FirstCell(), days = DateTime.DaysInMonth(_viewYear, _viewMonth);
            DateTime today = plan.TodayAtPlace;
            bool planMonth = plan.year == _viewYear && plan.month == _viewMonth;
            bool todayMonth = today.Year == _viewYear && today.Month == _viewMonth;

            for (int i = 0; i < dayButtons.Length; i++)
            {
                if (dayButtons[i] == null) continue;
                int day = i - offset + 1;
                bool inMonth = day >= 1 && day <= days;
                Ui.Show(dayButtons[i].gameObject, inMonth);
                if (!inMonth) continue;

                bool selected = planMonth && plan.day == day;
                if (dayLabels != null && i < dayLabels.Length && dayLabels[i] != null)
                {
                    dayLabels[i].text = day.ToString(CultureInfo.InvariantCulture);
                    dayLabels[i].color = selected ? selectedInk : dayInk;
                    dayLabels[i].fontStyle = selected ? FontStyles.Bold : FontStyles.Normal;
                }
                if (daySelected != null && i < daySelected.Length) Ui.Show(daySelected[i], selected);
                if (dayToday != null && i < dayToday.Length) Ui.Show(dayToday[i], todayMonth && today.Day == day && !selected);
                if (dayMoon != null && i < dayMoon.Length && dayMoon[i] != null)
                {
                    int phase = _phase[day];
                    Ui.Show(dayMoon[i].gameObject, phase != 0);
                    if (phase != 0)
                    {
                        dayMoon[i].sprite = phase == 1 ? fullMoonSprite : newMoonSprite;
                        // On the selected (cyan) day the marks turn dark, like its number.
                        dayMoon[i].color = selected ? selectedInk : (phase == 1 ? fullMoonColor : newMoonColor);
                    }
                }
            }
        }

        /// <summary>
        /// Marks the days on which the moon is fullest and newest, judged at local noon of each day.
        /// A full moon is the day the lit fraction peaks; a new moon the day it bottoms out.
        /// </summary>
        void ComputePhases()
        {
            int key = HashCode.Combine(_viewYear, _viewMonth, plan.utcOffsetHours);
            if (key == _phaseKey) return;
            _phaseKey = key;
            int days = DateTime.DaysInMonth(_viewYear, _viewMonth);
            var lit = new double[days + 2];
            var noon = new DateTime(_viewYear, _viewMonth, 1, 12, 0, 0, DateTimeKind.Unspecified);
            for (int k = 0; k < days + 2; k++)
            {
                DateTime utc = DateTime.SpecifyKind(noon.AddDays(k - 1).AddHours(-plan.utcOffsetHours), DateTimeKind.Utc);
                lit[k] = SunMoon.Phase(utc).IlluminatedFraction;
            }
            for (int day = 1; day <= days; day++)
            {
                double before = lit[day - 1], here = lit[day], after = lit[day + 1];
                _phase[day] = here > before && here >= after && here > 0.9 ? 1
                            : here < before && here <= after && here < 0.1 ? 2 : 0;
            }
        }

        /// <summary>1 if the moon is full on that day of the shown month, 2 if new, 0 otherwise. For tests.</summary>
        public int PhaseOn(int day)
        {
            ComputePhases();
            return day >= 1 && day < _phase.Length ? _phase[day] : 0;
        }
    }
}
