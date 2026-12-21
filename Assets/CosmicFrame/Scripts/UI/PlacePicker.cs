using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// Chooses where in the world the map shows: a short list of landmarks, plus "centre on target"
    /// to move the map so the chosen target sits in the middle.
    /// </summary>
    public class PlacePicker : MonoBehaviour
    {
        [Serializable]
        public struct Preset
        {
            public string label;       // short, for the button
            public string placeName;   // full name
            public double latitude, longitude;
            public string timeZoneId;  // IANA id, used for daylight-saving-aware offsets where available
            public float utcOffsetHours;
        }

        public PlanState plan;
        public AlignmentController alignment;
        public Preset[] presets;
        public Button[] buttons;
        public Graphic[] selectedMarks;
        public Button centreOnTargetButton;

        void Awake()
        {
            for (int i = 0; i < buttons.Length && i < presets.Length; i++)
            {
                int index = i;
                buttons[i].onClick.AddListener(() => Choose(index));
            }
            if (centreOnTargetButton != null) centreOnTargetButton.onClick.AddListener(CentreOnTarget);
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

        void Choose(int index)
        {
            Sfx.Play(SfxId.Tap);
            Preset p = presets[index];
            if (alignment != null) alignment.ClearTarget();
            plan.SetPlace(p.placeName, p.latitude, p.longitude, 0, p.utcOffsetHours, p.timeZoneId);
        }

        /// <summary>Moves the map so the current target becomes its centre.</summary>
        void CentreOnTarget()
        {
            if (alignment == null || !alignment.HasTarget) return;
            Sfx.Play(SfxId.Tap);
            Vector3 t = alignment.TargetM;
            double lat = plan.latitude + t.z / 111320.0;
            double lon = plan.longitude + t.x / (111320.0 * Math.Cos(plan.latitude * Math.PI / 180.0));
            alignment.ClearTarget();
            plan.SetPlace(plan.placeName, lat, lon, plan.groundHeightM, plan.utcOffsetHours, plan.timeZoneId);
        }

        void Refresh()
        {
            for (int i = 0; i < selectedMarks.Length && i < presets.Length; i++)
            {
                bool here = Math.Abs(presets[i].latitude - plan.latitude) < 0.02 && Math.Abs(presets[i].longitude - plan.longitude) < 0.02;
                var mark = selectedMarks[i].gameObject;   // cyan outline with a check, so colour is not the only cue
                if (mark.activeSelf != here) mark.SetActive(here);
            }
            if (centreOnTargetButton != null) centreOnTargetButton.interactable = alignment != null && alignment.HasTarget;
        }
    }
}
