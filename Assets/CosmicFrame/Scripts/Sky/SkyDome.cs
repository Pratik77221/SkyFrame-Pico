using System;
using System.Collections.Generic;
using CosmicFrame.Astro;
using TMPro;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// The dome over the map disc: today's sun path (gold) and moon path (silver), hour marks,
    /// the sun and moon at the chosen time, and the light that casts shadows on the map.
    /// Local axes follow the stage: +X east, +Y up, +Z north.
    /// </summary>
    public class SkyDome : MonoBehaviour
    {
        [Header("Wiring")]
        public PlanState plan;
        public LineRenderer sunPathTemplate;
        public LineRenderer moonPathTemplate;
        public Transform sunMarker;
        public Transform moonMarker;
        public Renderer moonRenderer;
        public Light sunLight;
        public TextMeshPro hourLabelTemplate;

        [Header("Look")]
        public float domeRadius = 0.42f;
        [Tooltip("Minutes between samples along each path.")]
        public int pathStepMinutes = 4;
        [Tooltip("Paths are drawn down to this apparent altitude, in degrees.")]
        public float horizonCutDeg = -0.6f;
        [Tooltip("Opacity of the path of the body that is not selected.")]
        public float otherPathAlpha = 0.4f;
        [Tooltip("How much the dome's radius grows for every unit its base rises with the target. A tall tower on a small area gets a higher and bigger sky, with the same shape.")]
        public float domeGrowth = 0.2f;
        [Tooltip("Closest a path may come to the target it is drawn through, as a fraction of the dome radius.")]
        public float minReach = 0.45f;
        [Tooltip("Opacity of the ring that marks the horizon as seen from the target, once the dome has risen off the map.")]
        public float horizonRingAlpha = 0.4f;
        public Color horizonRingColor = new Color(0.53f, 0.59f, 0.67f);
        [Tooltip("Line widths in metres. Zero keeps the width of the template in the scene.")]
        public float sunPathWidth = 0.003f;
        public float moonPathWidth = 0.0018f;
        public float horizonRingWidth = 0.0015f;
        [Tooltip("Size of the sun disc relative to the one in the scene.")]
        public float sunSize = 0.72f;
        [Tooltip("An hour number is shown every this many hours along the sun's path.")]
        public int hourLabelEvery = 2;
        [Tooltip("How long the dome takes to settle on a new size, in seconds.")]
        public float growSeconds = 0.3f;
        [Tooltip("How much the sun, moon, hour marks and line widths grow with the dome: 0 = not at all, 1 = fully.")]
        [Range(0f, 1f)] public float sizeFollow = 0f;
        public float sunLightIntensity = 1.6f;
        public float moonLightIntensity = 0.12f;
        public Color sunLightColor = new Color(1f, 0.96f, 0.88f);
        public Color lowSunLightColor = new Color(1f, 0.62f, 0.36f);
        public Color moonLightColor = new Color(0.62f, 0.72f, 1f);

        /// <summary>Sun position at the plan's current time.</summary>
        public SkyPosition Sun { get; private set; }
        /// <summary>Moon position at the plan's current time.</summary>
        public SkyPosition Moon { get; private set; }
        public MoonPhase Phase { get; private set; }

        readonly List<LineRenderer> _sunLines = new List<LineRenderer>();
        readonly List<LineRenderer> _moonLines = new List<LineRenderer>();
        readonly List<TextMeshPro> _labels = new List<TextMeshPro>();
        readonly List<List<Vector3>> _sunSegs = new List<List<Vector3>>();
        readonly List<List<Vector3>> _moonSegs = new List<List<Vector3>>();
        readonly List<Vector3> _hourDirs = new List<Vector3>();
        readonly List<int> _hours = new List<int>();
        Vector3[] _buffer = new Vector3[512];
        int _builtDayKey = int.MinValue;
        float _radius, _radiusVel;       // the dome's size right now; it eases towards GoalRadius
        bool _radiusKnown, _sizesKnown;
        float _sunWidth, _moonWidth;
        Vector3 _sunScale, _moonScale, _labelScale;

        float _baseY, _baseVel;          // height of the dome's base (its horizon) above the map; eases towards GoalBase
        LineRenderer _ring;

        /// <summary>The dome's radius right now, in stage units.</summary>
        public float Radius => _radiusKnown ? _radius : GoalRadius();

        /// <summary>Centre of the dome: on the map's axis, at the height of the target.</summary>
        public Vector3 Centre => new Vector3(0f, _radiusKnown ? _baseY : GoalBase(), 0f);

        /// <summary>
        /// The sky is drawn as seen from the target, so its horizon is level with the target. The dome's base
        /// therefore rises with the target, and the dome grows as it rises: a tall tower on a small area gets
        /// the same hoop over the map, higher and bigger, instead of a flat strip or a small arc on its tip.
        /// </summary>
        float GoalBase() => Mathf.Max(0f, _anchor.y);
        float GoalRadius() => domeRadius + domeGrowth * GoalBase();
        Vector3 _anchor;                 // the point the sky is drawn through (dome-local); zero = map centre

        static readonly int LightDirId = Shader.PropertyToID("_LightDirBB");
        MaterialPropertyBlock _mpb;

        void OnEnable()
        {
            if (plan != null) plan.Changed += Refresh;
            if (sunPathTemplate != null) sunPathTemplate.gameObject.SetActive(false);
            if (moonPathTemplate != null) moonPathTemplate.gameObject.SetActive(false);
            if (hourLabelTemplate != null) hourLabelTemplate.gameObject.SetActive(false);
            if (!_sizesKnown)
            {
                _sizesKnown = true;
                _sunWidth = sunPathTemplate != null ? sunPathTemplate.widthMultiplier : 0.0045f;
                _moonWidth = moonPathTemplate != null ? moonPathTemplate.widthMultiplier : 0.003f;
                _sunScale = sunMarker != null ? sunMarker.localScale : Vector3.one;
                _moonScale = moonMarker != null ? moonMarker.localScale : Vector3.one;
                _labelScale = hourLabelTemplate != null ? hourLabelTemplate.transform.localScale : Vector3.one;
            }
            Refresh();
        }

        void OnDisable()
        {
            if (plan != null) plan.Changed -= Refresh;
        }

        public void Refresh()
        {
            if (plan == null) return;
            if (_builtDayKey != plan.DayKey)
            {
                ComputeDirections();
                Layout();
                _builtDayKey = plan.DayKey;
            }
            UpdateBodies();
        }

        void Update()
        {
            if (plan == null) return;
            float goal = GoalRadius(), goalY = GoalBase();
            if (!_radiusKnown) { _radius = goal; _baseY = goalY; _radiusKnown = true; _radiusVel = _baseVel = 0f; return; }
            if (Mathf.Approximately(_radius, goal) && Mathf.Approximately(_baseY, goalY)) return;
            if (Mathf.Abs(goal - _radius) < 0.0005f && Mathf.Abs(goalY - _baseY) < 0.0005f)
            {
                _radius = goal;
                _baseY = goalY;
            }
            else
            {
                float dt = Time.unscaledDeltaTime;
                _radius = Mathf.SmoothDamp(_radius, goal, ref _radiusVel, growSeconds, Mathf.Infinity, dt);
                _baseY = Mathf.SmoothDamp(_baseY, goalY, ref _baseVel, growSeconds, Mathf.Infinity, dt);
            }
            Layout();
            UpdateBodies();
        }

        /// <summary>Unit direction (stage-local) towards a compass bearing and altitude.</summary>
        public static Vector3 LocalDirection(double azimuthDeg, double altitudeDeg)
        {
            SunMoon.Direction(azimuthDeg, altitudeDeg, out double e, out double u, out double n);
            return new Vector3((float)e, (float)u, (float)n);
        }

        // ------------------------------------------------------------ sight line

        /// <summary>
        /// The sun and moon are so far away that they lie in the same direction from every spot on the map.
        /// A dome of half a metre cannot show that: drawn around the map centre, the line from the standing
        /// spot through the target misses the body's marker. So while there is a target, the paths and
        /// markers are drawn as seen through the target instead: the sight line then ends exactly on the body.
        /// </summary>
        /// <param name="has">There is a target. The sky stays drawn through it for as long as it exists, whether
        /// or not the body is up, so the path does not jump while the time is scrubbed.</param>
        public void ShowSightline(bool has, SkyBody body, Vector3 targetWorld)
        {
            Transform frame = sunMarker != null && sunMarker.parent != null ? sunMarker.parent : transform;
            Vector3 anchor = has ? frame.InverseTransformPoint(targetWorld) : Vector3.zero;
            bool rebuild = (anchor - _anchor).sqrMagnitude > 1e-8f;
            _anchor = anchor;
            if (_activeBody != body)
            {
                _activeBody = body;
                Emphasise();
            }
            if (plan == null) return;
            if (rebuild) Layout();
            UpdateBodies();
        }

        /// <summary>Where a sight line through the target ends on the dome when it runs in this world direction.</summary>
        public Vector3 WorldPointAlong(Vector3 worldDirection)
        {
            Transform frame = sunMarker != null && sunMarker.parent != null ? sunMarker.parent : transform;
            Vector3 d = frame.InverseTransformDirection(worldDirection);
            if (d.sqrMagnitude < 1e-12f) return frame.position;
            return frame.TransformPoint(OnDome(d.normalized, Radius));
        }

        /// <summary>World position of a body's marker, which is where a sight line through the target ends.</summary>
        public bool TryBodyPosition(SkyBody body, out Vector3 world)
        {
            Transform m = body == SkyBody.Sun ? sunMarker : moonMarker;
            world = m != null ? m.position : default;
            return m != null && m.gameObject.activeSelf;
        }

        /// <summary>
        /// Where a sky direction lands when looked at through the anchor point: on the dome (see
        /// <see cref="Centre"/>), and never closer to the anchor than <see cref="minReach"/> of the radius,
        /// which matters for a target right at the rim.
        /// </summary>
        Vector3 OnDome(Vector3 dir, float radius)
        {
            Vector3 rel = _anchor - Centre;
            float b = Vector3.Dot(rel, dir);
            float disc = b * b - rel.sqrMagnitude + radius * radius;
            float reach = disc > 0f ? -b + Mathf.Sqrt(disc) : 0f;
            return _anchor + dir * Mathf.Max(reach, radius * minReach);
        }

        SkyBody _activeBody = SkyBody.Moon;

        /// <summary>The path of the body being planned for is drawn at full strength, the other one faint.</summary>
        void Emphasise()
        {
            Fade(_sunLines, _activeBody == SkyBody.Sun ? 1f : otherPathAlpha);
            Fade(_moonLines, _activeBody == SkyBody.Moon ? 1f : otherPathAlpha);
        }

        static void Fade(List<LineRenderer> lines, float alpha)
        {
            var c = new Color(1f, 1f, 1f, alpha);
            foreach (var l in lines) { l.startColor = c; l.endColor = c; }
        }

        // ------------------------------------------------------------ paths

        /// <summary>The sky directions of the day: worked out once per day and place, then only laid out again.</summary>
        void ComputeDirections()
        {
            Sample(true, _sunSegs);
            Sample(false, _moonSegs);
            _hourDirs.Clear();
            _hours.Clear();
            for (int h = 0; h < 24; h++)
            {
                var p = SunMoon.Sun(plan.UtcAt(h * 60), plan.latitude, plan.longitude, plan.groundHeightM);
                if (p.AltitudeDeg < 2.0 || h % Mathf.Max(1, hourLabelEvery) != 0) continue;
                _hours.Add(h);
                _hourDirs.Add(LocalDirection(p.AzimuthDeg, p.AltitudeDeg));
            }
        }

        void Sample(bool sun, List<List<Vector3>> segs)
        {
            segs.Clear();
            List<Vector3> run = null;
            int step = Mathf.Max(1, pathStepMinutes);
            for (int m = 0; m <= 1440; m += step)
            {
                var p = sun ? SunMoon.Sun(plan.UtcAt(m), plan.latitude, plan.longitude, plan.groundHeightM)
                            : SunMoon.Moon(plan.UtcAt(m), plan.latitude, plan.longitude, plan.groundHeightM);
                bool up = p.AltitudeDeg >= horizonCutDeg;
                if (up)
                {
                    if (run == null) run = new List<Vector3>();
                    run.Add(LocalDirection(p.AzimuthDeg, p.AltitudeDeg));
                }
                if ((!up || m + step > 1440) && run != null)
                {
                    if (run.Count > 1) segs.Add(run);
                    run = null;
                }
            }
        }

        /// <summary>Puts the paths, hour marks and sizes where the dome is now.</summary>
        void Layout()
        {
            float r = Radius;
            float size = Mathf.Lerp(1f, r / Mathf.Max(domeRadius, 1e-4f), sizeFollow);
            Lay(_sunSegs, sunPathTemplate, _sunLines, r, (sunPathWidth > 0f ? sunPathWidth : _sunWidth) * size);
            Lay(_moonSegs, moonPathTemplate, _moonLines, r, (moonPathWidth > 0f ? moonPathWidth : _moonWidth) * size);

            if (hourLabelTemplate != null)
            {
                for (int i = 0; i < _labels.Count; i++)
                    if (i >= _hours.Count && _labels[i].gameObject.activeSelf) _labels[i].gameObject.SetActive(false);
                for (int i = 0; i < _hours.Count; i++)
                {
                    while (_labels.Count <= i)
                    {
                        var n = Instantiate(hourLabelTemplate, hourLabelTemplate.transform.parent);
                        n.name = "Hour " + _labels.Count;
                        _labels.Add(n);
                    }
                    var label = _labels[i];
                    if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
                    string text = _hours[i].ToString("00");
                    if (label.text != text) label.text = text;
                    label.transform.localPosition = OnDome(_hourDirs[i], r * 1.06f);
                    label.transform.localScale = _labelScale * size;
                }
            }
            if (sunMarker != null) sunMarker.localScale = _sunScale * (size * sunSize);
            if (moonMarker != null) moonMarker.localScale = _moonScale * size;
            LayRing(r, (horizonRingWidth > 0f ? horizonRingWidth : _moonWidth) * size);
            Emphasise();
        }

        /// <summary>
        /// The horizon as seen from the target: the circle the paths rise from and set on. On the map itself
        /// the disc's rim does that job; once the dome has risen with a tall target, this ring takes over.
        /// </summary>
        void LayRing(float radius, float width)
        {
            if (moonPathTemplate == null) return;
            float y = Centre.y;
            float alpha = Mathf.InverseLerp(0.04f, 0.12f, y) * horizonRingAlpha;
            if (alpha <= 0.001f)
            {
                if (_ring != null && _ring.gameObject.activeSelf) _ring.gameObject.SetActive(false);
                return;
            }
            const int n = 96;
            if (_ring == null)
            {
                _ring = Instantiate(moonPathTemplate, moonPathTemplate.transform.parent);
                _ring.name = "Horizon Ring";
                _ring.useWorldSpace = false;
                _ring.loop = true;
                _ring.positionCount = n;
            }
            if (!_ring.gameObject.activeSelf) _ring.gameObject.SetActive(true);
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                _ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius));
            }
            _ring.widthMultiplier = width;
            var c = new Color(horizonRingColor.r, horizonRingColor.g, horizonRingColor.b, alpha);
            _ring.startColor = c;
            _ring.endColor = c;
        }

        void Lay(List<List<Vector3>> segs, LineRenderer template, List<LineRenderer> pool, float radius, float width)
        {
            if (template == null) return;
            for (int i = segs.Count; i < pool.Count; i++)
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
            for (int i = 0; i < segs.Count; i++)
            {
                while (pool.Count <= i)
                {
                    var l = Instantiate(template, template.transform.parent);
                    l.name = template.name.Replace("Template", "") + " " + pool.Count;
                    pool.Add(l);
                }
                var dirs = segs[i];
                if (_buffer.Length < dirs.Count) _buffer = new Vector3[dirs.Count * 2];
                for (int k = 0; k < dirs.Count; k++) _buffer[k] = OnDome(dirs[k], radius);
                var line = pool[i];
                if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
                line.useWorldSpace = false;
                line.widthMultiplier = width;
                line.positionCount = dirs.Count;
                line.SetPositions(_buffer);
            }
        }

        // ------------------------------------------------------------ sun, moon, light

        void UpdateBodies()
        {
            DateTime utc = plan.Utc;
            Sun = SunMoon.Sun(utc, plan.latitude, plan.longitude, plan.groundHeightM);
            Moon = SunMoon.Moon(utc, plan.latitude, plan.longitude, plan.groundHeightM);
            Phase = SunMoon.Phase(utc);

            Vector3 sunDir = LocalDirection(Sun.AzimuthDeg, Sun.AltitudeDeg);
            Vector3 moonDir = LocalDirection(Moon.AzimuthDeg, Moon.AltitudeDeg);

            if (sunMarker != null)
            {
                sunMarker.localPosition = OnDome(sunDir, Radius);
                sunMarker.gameObject.SetActive(Sun.AltitudeDeg > -1.0);
            }
            if (moonMarker != null)
            {
                moonMarker.localPosition = OnDome(moonDir, Radius);
                moonMarker.gameObject.SetActive(Moon.AltitudeDeg > -1.0);
            }

            if (sunLight != null)
            {
                bool day = Sun.AltitudeDeg > -4.0;
                Vector3 worldDir = transform.TransformDirection(day ? sunDir : moonDir);
                // Keep the light a little above the horizon so shadows stay stable at sunrise and sunset.
                if (worldDir.y < 0.03f) worldDir = new Vector3(worldDir.x, 0.03f, worldDir.z).normalized;
                sunLight.transform.rotation = Quaternion.LookRotation(-worldDir, Vector3.up);
                if (day)
                {
                    float t = Mathf.InverseLerp(-4f, 12f, (float)Sun.AltitudeDeg);
                    sunLight.color = Color.Lerp(lowSunLightColor, sunLightColor, t);
                    sunLight.intensity = Mathf.Lerp(0.15f, sunLightIntensity, Mathf.SmoothStep(0f, 1f, t));
                }
                else
                {
                    sunLight.color = moonLightColor;
                    sunLight.intensity = Moon.AltitudeDeg > 0 ? moonLightIntensity * (float)Phase.IlluminatedFraction + 0.03f : 0.03f;
                }
            }
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 camPos = cam.transform.position;
            Billboard(sunMarker, camPos);
            Billboard(moonMarker, camPos);
            for (int i = 0; i < _labels.Count; i++)
                if (_labels[i].gameObject.activeSelf) Billboard(_labels[i].transform, camPos);
            UpdateMoonPhaseShading();
        }

        static void Billboard(Transform t, Vector3 camPos)
        {
            if (t == null || !t.gameObject.activeInHierarchy) return;
            Vector3 toCam = camPos - t.position;
            if (toCam.sqrMagnitude < 1e-6f) return;
            // Unity quads and TextMeshPro text are both read from their -Z side, so +Z points away from the viewer.
            t.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
        }

        /// <summary>
        /// Lights the moon disc so its phase matches the real one and the bright side points at the sun marker.
        /// </summary>
        void UpdateMoonPhaseShading()
        {
            if (moonRenderer == null || moonMarker == null || sunMarker == null || !moonMarker.gameObject.activeInHierarchy) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            // Phase angle: 0 = full, 180 = new.
            float k = Mathf.Clamp01((float)Phase.IlluminatedFraction);
            float phase = Mathf.Acos(Mathf.Clamp(2f * k - 1f, -1f, 1f));

            // Direction to the sun, flattened into the disc's plane (disc local: x right, y up, -z to viewer).
            Vector3 toSunLocal = moonMarker.InverseTransformDirection(sunMarker.position - moonMarker.position);
            Vector2 inPlane = new Vector2(toSunLocal.x, toSunLocal.y);
            if (inPlane.sqrMagnitude < 1e-8f) inPlane = Vector2.right;
            inPlane.Normalize();

            Vector3 light = new Vector3(inPlane.x * Mathf.Sin(phase), inPlane.y * Mathf.Sin(phase), Mathf.Cos(phase));
            moonRenderer.GetPropertyBlock(_mpb);
            _mpb.SetVector(LightDirId, light);
            moonRenderer.SetPropertyBlock(_mpb);
        }
    }
}
