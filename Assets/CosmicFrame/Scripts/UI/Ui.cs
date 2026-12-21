using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>Small helpers shared by the panels.</summary>
    public static class Ui
    {
        /// <summary>
        /// Switches a button on or off. A button that is off also fades its icon and label, so it reads
        /// as unavailable at a glance and not only by the colour of its surface.
        /// </summary>
        public static void SetEnabled(Button button, bool on)
        {
            if (button == null) return;
            if (button.interactable != on) button.interactable = on;
            var group = button.GetComponent<CanvasGroup>();
            if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
            float alpha = on ? 1f : 0.42f;
            if (!Mathf.Approximately(group.alpha, alpha)) group.alpha = alpha;
            // A button that is off must not swallow pokes meant for nothing.
            if (group.blocksRaycasts != on) group.blocksRaycasts = on;
        }

        public static void Show(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        /// <summary>A time of day as 12:40.</summary>
        public static string Clock(float minute)
        {
            int m = Mathf.Clamp(Mathf.RoundToInt(minute), 0, 1439);
            return (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }

        /// <summary>A time of day to the second, as 12:38:54.</summary>
        public static string ClockSeconds(float minute)
        {
            int s = Mathf.Clamp(Mathf.RoundToInt(minute * 60f), 0, 86399);
            return (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00");
        }

        /// <summary>A span of minutes in words: "45 s", "14 min", "2 h 05 min".</summary>
        public static string Span(float minutes)
        {
            float m = Mathf.Abs(minutes);
            if (m < 1f) return Mathf.Max(1, Mathf.RoundToInt(m * 60f)) + " s";
            int whole = Mathf.RoundToInt(m);
            if (whole < 60) return whole + " min";
            return (whole / 60) + " h " + (whole % 60).ToString("00") + " min";
        }
    }
}
