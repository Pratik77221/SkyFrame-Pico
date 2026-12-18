using System;
using System.Collections.Generic;
using SkyFrame.Astro;
using SkyFrame.Interaction;
using SkyFrame.Planning;
using UnityEngine;
using UnityEngine.UI;

namespace SkyFrame.App
{
    /// <summary>
    /// A 24-hour time scrubber for the selected local day. The track is coloured by the real light at the
    /// landmark (night, twilight, blue hour, golden hour, daylight), a thin strip below shows when the moon
    /// is up, and amber marks show found shots on this day. Poke or drag along it to change the time.
    /// Ported from the Quest version of SkyFrame (TimelinePanel), rebuilt for hand input.
    /// </summary>
    public class TimelineBar : MonoBehaviour
    {
        const int Slots = 144;                 // 10-minute slots in a day
        const float TrackWidth = 500f;         // canvas units (mm)
        const float TrackHeight = 26f;

        static readonly Color Night = new Color(0.04f, 0.08f, 0.15f);
        static readonly Color Twilight = new Color(0.14f, 0.20f, 0.36f);
        static readonly Color Blue = new Color(0.24f, 0.39f, 0.72f);
        static readonly Color Golden = new Color(1.00f, 0.70f, 0.28f);
        static readonly Color Day = new Color(0.56f, 0.76f, 1.00f);

        Action<DateTime> _onPick;
        RectTransform _canvas, _track, _knob;
        RawImage _lightImage, _moonImage;
        Texture2D _lightTex, _moonTex;
        Text _time, _date;
        readonly List<RectTransform> _marks = new List<RectTransform>();
        Landmark _landmark;
        DateTime _localDate;
        bool _built;

        public Transform Root => _canvas;

        /// <summary>Creates the bar under <paramref name="parent"/>; <paramref name="onPick"/> gets the picked UTC time.</summary>
        public void Build(Transform parent, Action<DateTime> onPick)
        {
            _onPick = onPick;
            _canvas = UiFactory.Canvas(parent, "TimelineCanvas", new Vector2(540, 112));
            UiFactory.Panel(_canvas, Vector2.zero, new Vector2(540, 112), new Color(0.05f, 0.06f, 0.09f, 0.85f), "Background");

            _time = UiFactory.Label(_canvas, new Vector2(-180, 36), new Vector2(160, 30), "", 22, TextAnchor.MiddleLeft, Color.white);
            _date = UiFactory.Label(_canvas, new Vector2(40, 36), new Vector2(300, 30), "", 13, TextAnchor.MiddleLeft, new Color(0.75f, 0.8f, 0.9f));
            UiFactory.Label(_canvas, new Vector2(175, 36), new Vector2(160, 30), "poke or drag the bar", 11, TextAnchor.MiddleRight, new Color(0.55f, 0.6f, 0.7f));

            _lightTex = NewStripTexture();
            _moonTex = NewStripTexture();
            _lightImage = Strip(_canvas, "LightTrack", new Vector2(0, 0), new Vector2(TrackWidth, TrackHeight), _lightTex);
            _moonImage = Strip(_canvas, "MoonStrip", new Vector2(0, -18), new Vector2(TrackWidth, 5), _moonTex);
            _track = (RectTransform)_lightImage.transform;
            UiFactory.Label(_canvas, new Vector2(-TrackWidth / 2f - 2f, -18), new Vector2(30, 12), "moon", 8, TextAnchor.MiddleRight, new Color(0.7f, 0.75f, 0.85f))
                .rectTransform.pivot = new Vector2(1f, 0.5f);

            // Hour labels.
            for (int h = 0; h <= 24; h += 6)
            {
                float x = -TrackWidth / 2f + TrackWidth * h / 24f;
                UiFactory.Label(_canvas, new Vector2(x, -36), new Vector2(40, 16), $"{h:00}", 10, TextAnchor.MiddleCenter, new Color(0.6f, 0.65f, 0.75f));
            }

            // Knob for the current time.
            var knob = UiFactory.Panel(_canvas, Vector2.zero, new Vector2(4, TrackHeight + 14), Color.white, "Knob");
            knob.raycastTarget = false;
            _knob = (RectTransform)knob.transform;

            // The whole track is one continuous "button": poke, click or drag to scrub.
            var box = _lightImage.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(TrackWidth, TrackHeight + 20, 16f);
            box.isTrigger = true;
            var button = _lightImage.gameObject.AddComponent<SpatialButton>();
            button.Continuous = true;
            button.OnPressedAt = Pick;

            _built = true;
        }

        /// <summary>Places the bar just below the main panel, in the panel's own space.</summary>
        public void PlaceBelow(Transform panel, float panelHeightMm)
        {
            if (_canvas == null) return;
            _canvas.SetParent(panel, false);
            _canvas.localPosition = new Vector3(0, -(panelHeightMm / 2f + 64f) * 0.001f, 0);
            _canvas.localRotation = Quaternion.identity;
        }

        /// <summary>Updates the bar for this place and moment, with marks for found shots on this day.</summary>
        public void Show(Landmark lm, DateTime utc, IReadOnlyList<Alignment> results)
        {
            if (!_built) return;
            DateTime local = lm.ToLocal(utc);
            if (lm != _landmark || local.Date != _localDate)
            {
                _landmark = lm;
                _localDate = local.Date;
                PaintDay(lm, _localDate);
            }

            _knob.anchoredPosition = new Vector2(XFor(local.TimeOfDay.TotalMinutes), 0);
            _time.text = local.ToString("HH:mm");
            string summer = lm.IsDaylightSaving(utc) ? ", summer time" : "";
            _date.text = $"{local:ddd dd MMM yyyy} · {lm.City}{summer}";

            // Amber marks for shots found on this local day.
            int used = 0;
            if (results != null)
            {
                foreach (var a in results)
                {
                    DateTime l = lm.ToLocal(a.Utc);
                    if (l.Date != _localDate) continue;
                    if (used == _marks.Count)
                    {
                        var m = UiFactory.Panel(_canvas, Vector2.zero, new Vector2(8, 8), new Color(1f, 0.62f, 0.15f), "ShotMark");
                        m.raycastTarget = false;
                        _marks.Add((RectTransform)m.transform);
                    }
                    var mark = _marks[used++];
                    mark.gameObject.SetActive(true);
                    mark.anchoredPosition = new Vector2(XFor(l.TimeOfDay.TotalMinutes), TrackHeight / 2f + 10f);
                }
            }
            for (int i = used; i < _marks.Count; i++) _marks[i].gameObject.SetActive(false);
        }

        void Pick(Vector3 worldPoint)
        {
            if (_landmark == null) return;
            float x = _track.InverseTransformPoint(worldPoint).x;   // canvas units, 0 = centre
            float minutes = Mathf.Clamp01((x + TrackWidth / 2f) / TrackWidth) * 1439f;
            DateTime local = _localDate.AddMinutes(Mathf.Round(minutes));
            _onPick?.Invoke(_landmark.ToUtc(local));
        }

        static float XFor(double minutes) => -TrackWidth / 2f + TrackWidth * (float)(minutes / 1440.0);

        /// <summary>Colours the light track and the moon strip for one local day (10-minute slots).</summary>
        void PaintDay(Landmark lm, DateTime localDate)
        {
            DateTime startUtc = lm.ToUtc(localDate);
            var light = new Color[Slots];
            var moon = new Color[Slots];
            for (int i = 0; i < Slots; i++)
            {
                DateTime t = startUtc.AddMinutes(i * 10 + 5);
                double sunAlt = SunMoonCalculator.Sun(t, lm.Latitude, lm.Longitude).Altitude;
                light[i] = LightColor(sunAlt);
                bool moonUp = SunMoonCalculator.Moon(t, lm.Latitude, lm.Longitude).Altitude > 0;
                moon[i] = moonUp ? new Color(0.85f, 0.9f, 1f, 1f) : new Color(1f, 1f, 1f, 0.08f);
            }
            _lightTex.SetPixels(light);
            _lightTex.Apply();
            _moonTex.SetPixels(moon);
            _moonTex.Apply();
        }

        /// <summary>The same light bands as the panel's light labels.</summary>
        static Color LightColor(double sunAltitude)
        {
            if (sunAltitude > DayLight.GoldenHigh) return Day;
            if (sunAltitude > DayLight.GoldenLow) return Golden;
            if (sunAltitude > DayLight.BlueLow) return Blue;
            if (sunAltitude > -18) return Twilight;
            return Night;
        }

        static Texture2D NewStripTexture() =>
            new Texture2D(Slots, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };

        static RawImage Strip(RectTransform parent, string name, Vector2 pos, Vector2 size, Texture tex)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<RawImage>();
            img.texture = tex;
            img.raycastTarget = false;
            return img;
        }
    }
}
