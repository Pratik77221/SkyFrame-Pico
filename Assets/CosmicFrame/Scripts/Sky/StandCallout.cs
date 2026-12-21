using TMPro;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// A small label above the standing figure on the map: "Shoot from here", with the distance to the
    /// target and the height of the sun or moon. It shows and hides with the figure, and always faces
    /// the viewer.
    /// </summary>
    public class StandCallout : MonoBehaviour
    {
        public AlignmentController alignment;
        public TMP_Text label;
        [Tooltip("Optional second line (distance · altitude). Without it both lines go in the label.")]
        public TMP_Text metrics;
        [Tooltip("The figure turns amber when the spot is inside a building; so does this label.")]
        public Color normalInk = Color.white, warnInk = new Color(1f, 0.7f, 0.25f);

        string _shown;

        void LateUpdate()
        {
            if (alignment == null || label == null) return;
            var r = alignment.Result;
            if (!r.Valid) return;
            string title = alignment.StandUnderRoof ? "Stand beside this spot" : "Shoot from here";
            string numbers = Distance(r.DistanceM) + "  ·  " + r.BodyAltitudeDeg.ToString("F1") + "°";
            string text = metrics != null ? title : title + "\n<size=75%><color=#BDBDBD>" + numbers + "</color></size>";
            if (text + numbers == _shown) return;
            _shown = text + numbers;
            label.text = text;
            label.color = alignment.StandUnderRoof ? warnInk : normalInk;
            if (metrics != null) metrics.text = numbers;
        }

        static string Distance(float metres) => metres >= 1000f ? (metres / 1000f).ToString("F2") + " km" : metres.ToString("F0") + " m";
    }
}
