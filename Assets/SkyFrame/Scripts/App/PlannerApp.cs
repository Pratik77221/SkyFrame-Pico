using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using SkyFrame.Astro;
using SkyFrame.Interaction;
using SkyFrame.Planning;
using UnityEngine;
using UnityEngine.UI;

namespace SkyFrame.App
{
    /// <summary>
    /// SkyFrame: plan photos where the sun or moon lines up with a famous landmark.
    /// Builds a tabletop diorama (landmark, photographer spot, line of sight, sun and moon
    /// with their paths for the day) and a control panel, all from code.
    /// </summary>
    public class PlannerApp : MonoBehaviour
    {
        // Diorama dimensions in metres.
        const float LandmarkModelHeight = 0.18f;
        const float DiscRadius = 0.30f;
        const float SkyRadius = 0.34f;

        static readonly float[] Distances = { 300f, 600f, 1000f, 2000f, 4000f };

        int _landmarkIndex;
        double _standBearing = 315;      // photographer stands north-west of the landmark
        int _distanceIndex = 2;
        DateTime _utc;
        readonly List<Alignment> _results = new List<Alignment>();
        string _resultsTitle = "Press <b>Find Sun</b> or <b>Find Moon</b> to search the next 60 days.";

        Transform _diorama, _landmarkRoot, _photographer, _sun, _moon;
        LineRenderer _sight;
        readonly LineRenderer[] _sunPath = new LineRenderer[2];
        readonly LineRenderer[] _moonPath = new LineRenderer[2];
        Transform _panel;
        Text _info, _resultsText;
        Material _sunMat, _moonMat, _landmarkMat;

        Landmark Current => Landmarks.All[_landmarkIndex];
        float Distance => Distances[_distanceIndex];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<PlannerApp>() != null) return;
            new GameObject("SkyFrame").AddComponent<PlannerApp>();
        }

        IEnumerator Start()
        {
            _utc = RoundToMinute(DateTime.UtcNow);
            Passthrough.TryEnable();

            // Give head tracking a moment so the scene is placed in front of the user.
            yield return new WaitForSeconds(0.75f);

            var pointer = gameObject.AddComponent<PointerInput>();
            pointer.Init(UiFactory.MakeMaterial(new Color(0.6f, 0.85f, 1f), 1.5f));

            BuildDiorama();
            BuildPanel();
            Recenter();
            Refresh();
        }

        // ---------- Scene building ----------

        void BuildDiorama()
        {
            _diorama = new GameObject("Diorama").transform;
            _diorama.SetParent(transform, false);

            var ground = UiFactory.MakeMaterial(new Color(0.10f, 0.13f, 0.17f, 1f));
            UiFactory.Primitive(PrimitiveType.Cylinder, _diorama, new Vector3(0, -0.004f, 0),
                new Vector3(DiscRadius * 2, 0.004f, DiscRadius * 2), ground, "Ground");

            var compass = UiFactory.Canvas(_diorama, "Compass", new Vector2(700, 700));
            compass.localRotation = Quaternion.Euler(90, 0, 0);
            compass.localPosition = new Vector3(0, 0.002f, 0);
            string[] labels = { "N", "E", "S", "W" };
            for (int i = 0; i < 4; i++)
            {
                float a = i * 90f * Mathf.Deg2Rad;
                var pos = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 280f;
                UiFactory.Label(compass, pos, new Vector2(60, 40), labels[i], 30, TextAnchor.MiddleCenter,
                    i == 0 ? new Color(1f, 0.45f, 0.4f) : new Color(0.8f, 0.85f, 0.9f));
            }

            _landmarkMat = UiFactory.MakeMaterial(new Color(0.85f, 0.82f, 0.75f));
            _landmarkRoot = new GameObject("Landmark").transform;
            _landmarkRoot.SetParent(_diorama, false);
            BuildLandmarkModel();

            _photographer = UiFactory.Primitive(PrimitiveType.Capsule, _diorama, Vector3.zero,
                new Vector3(0.012f, 0.012f, 0.012f), UiFactory.MakeMaterial(new Color(0.3f, 0.9f, 0.5f), 1f), "Photographer").transform;

            _sight = NewLine("LineOfSight", new Color(0.3f, 0.9f, 0.5f), 0.0025f);

            _sunMat = UiFactory.MakeMaterial(new Color(1f, 0.78f, 0.25f), 2.5f);
            _moonMat = UiFactory.MakeMaterial(new Color(0.85f, 0.9f, 1f), 1.2f);
            _sun = UiFactory.Primitive(PrimitiveType.Sphere, _diorama, Vector3.zero, Vector3.one * 0.035f, _sunMat, "Sun").transform;
            _moon = UiFactory.Primitive(PrimitiveType.Sphere, _diorama, Vector3.zero, Vector3.one * 0.025f, _moonMat, "Moon").transform;

            for (int i = 0; i < 2; i++)
            {
                _sunPath[i] = NewLine("SunPath" + i, new Color(1f, 0.7f, 0.2f), 0.0015f);
                _moonPath[i] = NewLine("MoonPath" + i, new Color(0.7f, 0.8f, 1f), 0.0015f);
            }
        }

        /// <summary>A simple stylised tower, scaled to the same model height for every landmark.</summary>
        void BuildLandmarkModel()
        {
            foreach (Transform c in _landmarkRoot) Destroy(c.gameObject);
            float h = LandmarkModelHeight;
            UiFactory.Primitive(PrimitiveType.Cube, _landmarkRoot, new Vector3(0, h * 0.2f, 0), new Vector3(0.05f, h * 0.4f, 0.05f), _landmarkMat, "Base");
            UiFactory.Primitive(PrimitiveType.Cube, _landmarkRoot, new Vector3(0, h * 0.55f, 0), new Vector3(0.032f, h * 0.3f, 0.032f), _landmarkMat, "Middle");
            UiFactory.Primitive(PrimitiveType.Cube, _landmarkRoot, new Vector3(0, h * 0.82f, 0), new Vector3(0.016f, h * 0.24f, 0.016f), _landmarkMat, "Top");
            UiFactory.Primitive(PrimitiveType.Cylinder, _landmarkRoot, new Vector3(0, h * 0.97f, 0), new Vector3(0.004f, h * 0.03f, 0.004f), _landmarkMat, "Spire");
        }

        LineRenderer NewLine(string name, Color color, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_diorama, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.sharedMaterial = UiFactory.MakeMaterial(color, 1.5f);
            lr.widthMultiplier = width;
            lr.positionCount = 0;
            return lr;
        }

        void BuildPanel()
        {
            _panel = new GameObject("Panel").transform;
            _panel.SetParent(transform, false);
            var canvas = UiFactory.Canvas(_panel, "PanelCanvas", new Vector2(540, 430));
            UiFactory.Panel(canvas, Vector2.zero, new Vector2(540, 430), new Color(0.05f, 0.06f, 0.09f, 0.85f), "Background");

            UiFactory.Label(canvas, new Vector2(0, 190), new Vector2(510, 40),
                "<b>SkyFrame</b>  ·  Sun & Moon Photo Planner", 20, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.5f));
            _info = UiFactory.Label(canvas, new Vector2(-128, 70), new Vector2(255, 200), "", 12);
            _resultsText = UiFactory.Label(canvas, new Vector2(132, 70), new Vector2(255, 200), "", 12);

            var size = new Vector2(80, 34);
            float x0 = -215, dx = 86;
            AddRow(canvas, -90, size, x0, dx,
                ("< Place", () => ChangeLandmark(-1)), ("Place >", () => ChangeLandmark(1)),
                ("-1 day", () => Shift(TimeSpan.FromDays(-1))), ("+1 day", () => Shift(TimeSpan.FromDays(1))),
                ("-1 hour", () => Shift(TimeSpan.FromHours(-1))), ("+1 hour", () => Shift(TimeSpan.FromHours(1))));
            AddRow(canvas, -132, size, x0, dx,
                ("-10 min", () => Shift(TimeSpan.FromMinutes(-10))), ("+10 min", () => Shift(TimeSpan.FromMinutes(10))),
                ("Move spot", RotateSpot), ("Distance", CycleDistance),
                ("Now", () => { _utc = RoundToMinute(DateTime.UtcNow); Refresh(); }), ("Recenter", Recenter));
            AddRow(canvas, -174, size, x0, dx,
                ("Find Sun", () => Search(Body.Sun)), ("Find Moon", () => Search(Body.Moon)),
                ("Go #1", () => Jump(0)), ("Go #2", () => Jump(1)), ("Go #3", () => Jump(2)), ("Go #4", () => Jump(3)));
        }

        void AddRow(RectTransform canvas, float y, Vector2 size, float x0, float dx, params (string label, Action action)[] buttons)
        {
            for (int i = 0; i < buttons.Length; i++)
                UiFactory.Button(canvas, new Vector2(x0 + dx * i, y), size, buttons[i].label, buttons[i].action);
        }

        // ---------- Actions ----------

        void ChangeLandmark(int delta)
        {
            _landmarkIndex = (_landmarkIndex + delta + Landmarks.All.Length) % Landmarks.All.Length;
            _results.Clear();
            _resultsTitle = "New place. Press <b>Find Sun</b> or <b>Find Moon</b>.";
            Refresh();
        }

        void Shift(TimeSpan by) { _utc = _utc.Add(by); Refresh(); }

        void RotateSpot()
        {
            _standBearing = (_standBearing + 45) % 360;
            _results.Clear();
            _resultsTitle = "Spot moved. Search again for this view.";
            Recenter();
            Refresh();
        }

        void CycleDistance()
        {
            _distanceIndex = (_distanceIndex + 1) % Distances.Length;
            _results.Clear();
            _resultsTitle = "Distance changed. Search again for this view.";
            Refresh();
        }

        void Search(Body body)
        {
            _results.Clear();
            _results.AddRange(AlignmentFinder.Find(body, Current, _standBearing, Distance, _utc, days: 60, maxResults: 4));
            _resultsTitle = _results.Count == 0
                ? $"No {body.ToString().ToLower()} alignment in the next 60 days from this spot. Try <b>Move spot</b>."
                : $"<b>{body} alignments</b> (next 60 days):";
            if (_results.Count > 0) _utc = _results[0].Utc;
            Refresh();
        }

        void Jump(int i)
        {
            if (i >= _results.Count) return;
            _utc = _results[i].Utc;
            Refresh();
        }

        /// <summary>Places the diorama and panel in front of the user; the view looks over the photographer's shoulder.</summary>
        void Recenter()
        {
            var cam = Camera.main;
            if (cam == null || _diorama == null) return;
            Vector3 head = cam.transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            _diorama.position = head + fwd * 0.62f + right * 0.15f + Vector3.down * 0.42f;
            // Rotate so the photographer's view bearing points away from the user.
            float viewBearing = (float)AlignmentFinder.ViewBearing(_standBearing);
            _diorama.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0, -viewBearing, 0);

            _panel.position = head + fwd * 0.42f - right * 0.30f + Vector3.down * 0.18f;
            _panel.rotation = Quaternion.LookRotation(_panel.position - head, Vector3.up);
        }

        // ---------- Display ----------

        void Refresh()
        {
            if (_diorama == null) return;
            var lm = Current;

            // Photographer spot and line of sight.
            float r = Mathf.Min(DiscRadius * 0.92f, LandmarkModelHeight * Distance / lm.HeightMeters);
            r = Mathf.Max(r, 0.06f);
            Vector3 spotDir = BearingToVector(_standBearing);
            _photographer.localPosition = spotDir * r + Vector3.up * 0.012f;

            Vector3 eye = spotDir * r + Vector3.up * 0.004f;
            Vector3 top = Vector3.up * LandmarkModelHeight;
            Vector3 beyond = eye + (top - eye).normalized * (r + SkyRadius);
            _sight.positionCount = 3;
            _sight.SetPositions(new[] { eye, top, beyond });

            SkyPosition sun = SunMoonCalculator.Sun(_utc, lm.Latitude, lm.Longitude);
            SkyPosition moon = SunMoonCalculator.Moon(_utc, lm.Latitude, lm.Longitude);
            PlaceBody(_sun, sun);
            PlaceBody(_moon, moon);
            DrawPath(Body.Sun, _sunPath);
            DrawPath(Body.Moon, _moonPath);

            DateTime local = lm.ToLocal(_utc);
            double view = AlignmentFinder.ViewBearing(_standBearing);
            double topAngle = AlignmentFinder.LandmarkAngularHeight(lm.HeightMeters, Distance);
            var sb = new StringBuilder();
            sb.AppendLine($"<b>{lm.Name}</b>, {lm.City}");
            sb.AppendLine($"{local:ddd dd MMM yyyy  HH:mm} local (UTC{lm.UtcOffsetHours:+0.#;-0.#;+0})");
            sb.AppendLine();
            sb.AppendLine($"<color=#FFC740>Sun</color>  {sun}  ·  {SunMoonCalculator.LightLabel(sun.Altitude)}");
            sb.AppendLine($"<color=#C8D8FF>Moon</color> {moon}");
            sb.AppendLine($"      {SunMoonCalculator.MoonPhaseName(_utc)}, {SunMoonCalculator.MoonIllumination(_utc) * 100:0}% lit");
            sb.AppendLine();
            sb.AppendLine($"<color=#55E58A>Your spot</color>: {Distance:0} m {AlignmentFinder.Compass(_standBearing)} of it");
            sb.AppendLine($"Look {AlignmentFinder.Compass(view)} ({view:0}°). Top of building at {topAngle:0.0}° up.");
            _info.text = sb.ToString();

            var rs = new StringBuilder(_resultsTitle).AppendLine();
            for (int i = 0; i < _results.Count; i++)
            {
                var a = _results[i];
                DateTime l = lm.ToLocal(a.Utc);
                string where = a.HeightFraction >= 1 ? "above the top" : a.HeightFraction > 0.66 ? "near the top" : a.HeightFraction > 0.33 ? "mid-height" : "low, near the base";
                rs.AppendLine($"#{i + 1}  {l:dd MMM  HH:mm}  alt {a.Position.Altitude:0.0}°, {where}");
            }
            if (_results.Count > 0) rs.AppendLine().Append("Times are standard time; add 1 h during daylight saving.");
            _resultsText.text = rs.ToString();
        }

        void PlaceBody(Transform body, SkyPosition p)
        {
            body.localPosition = SunMoonCalculator.ToDirection(p) * SkyRadius;
            body.gameObject.SetActive(p.Altitude > -2);
        }

        /// <summary>Draws the body's path above the horizon for the local calendar day.</summary>
        void DrawPath(Body body, LineRenderer[] segments)
        {
            var lm = Current;
            DateTime localMidnight = lm.ToLocal(_utc).Date;
            DateTime startUtc = lm.ToUtc(localMidnight);
            var current = new List<Vector3>();
            int seg = 0;
            foreach (var lr in segments) lr.positionCount = 0;

            for (int m = 0; m <= 24 * 60 && seg < segments.Length; m += 10)
            {
                var p = AlignmentFinder.Position(body, startUtc.AddMinutes(m), lm);
                if (p.Altitude >= 0)
                {
                    current.Add(SunMoonCalculator.ToDirection(p) * SkyRadius);
                }
                else if (current.Count > 0)
                {
                    Commit(segments[seg++], current);
                }
            }
            if (current.Count > 0 && seg < segments.Length) Commit(segments[seg], current);
        }

        static void Commit(LineRenderer lr, List<Vector3> pts)
        {
            lr.positionCount = pts.Count;
            lr.SetPositions(pts.ToArray());
            pts.Clear();
        }

        static Vector3 BearingToVector(double bearingDeg)
        {
            float a = (float)(bearingDeg * Mathf.Deg2Rad);
            return new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
        }

        static DateTime RoundToMinute(DateTime t) => new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, DateTimeKind.Utc);
    }
}
