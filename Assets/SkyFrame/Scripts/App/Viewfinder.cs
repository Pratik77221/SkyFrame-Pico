using System;
using SkyFrame.Astro;
using SkyFrame.Planning;
using UnityEngine;
using UnityEngine.UI;

namespace SkyFrame.App
{
    /// <summary>
    /// The shot as the camera would see it: a picture taken from the standing spot at eye height, aimed at
    /// the top of the landmark, with the sun and moon drawn at their true size, place and phase.
    ///
    /// A real-scale copy of the scene (landmark at its true height, ground, sun, moon) lives on its own layer,
    /// so the person at the table never sees it. A second camera on that layer renders into a texture shown
    /// in a floating window. Ported from the Quest version of SkyFrame, without the photoreal map.
    /// </summary>
    public class Viewfinder : MonoBehaviour
    {
        /// <summary>Layer used only by the real-scale scene and the viewfinder camera.</summary>
        public const int StageLayer = 30;
        public const float EyeHeightM = 1.6f;
        const float SensorHalfHeightMm = 12f;          // 35 mm full frame: 36 x 24 mm
        const float SkyDistance = 30000f;              // where the sun and moon quads are drawn, in metres
        const int Width = 768, Height = 512;

        public static readonly float[] LensesMm = { 24f, 50f, 200f, 600f };

        public bool IsOpen { get; private set; }
        public float LensMm => LensesMm[_lens];
        public Camera ShotCamera => _camera;
        public RenderTexture Picture => _picture;
        public void SetLens(int index) => _lens = Mathf.Clamp(index, 0, LensesMm.Length - 1);

        int _lens = 2;
        Transform _stage, _landmark, _sun, _moon, _ground, _window;
        Camera _camera;
        RenderTexture _picture;
        Material _sunMat, _moonMat, _landmarkMat, _groundMat;
        Texture2D _sunTex, _moonTex;
        Text _caption;
        double _moonPhaseDrawn = -1;
        Vector2 _moonLightDrawn;

        static readonly Color DaySky = new Color(0.40f, 0.60f, 0.86f);
        static readonly Color DuskSky = new Color(0.30f, 0.36f, 0.55f);
        static readonly Color NightSky = new Color(0.015f, 0.022f, 0.05f);
        static readonly Color LowSun = new Color(1f, 0.58f, 0.26f);
        static readonly Color HighSun = new Color(1f, 0.97f, 0.88f);

        // ---------------------------------------------------------------- setup

        public void Build(Transform windowParent)
        {
            BuildStage();
            BuildCamera();
            BuildWindow(windowParent);
            SetOpen(false);
        }

        void BuildStage()
        {
            _stage = new GameObject("ViewfinderStage").transform;
            _stage.SetParent(transform, false);

            _groundMat = UiFactory.MakeMaterial(new Color(0.30f, 0.33f, 0.37f));
            _ground = Layered(UiFactory.Primitive(PrimitiveType.Plane, _stage, Vector3.zero, Vector3.one * 8000f, _groundMat, "Ground")).transform;

            _landmarkMat = UiFactory.MakeMaterial(new Color(0.80f, 0.77f, 0.70f));
            _landmark = new GameObject("Landmark").transform;
            _landmark.SetParent(_stage, false);
            // A unit-height tower; scaled to the real landmark height each update.
            Layered(UiFactory.Primitive(PrimitiveType.Cube, _landmark, new Vector3(0, 0.2f, 0), new Vector3(0.28f, 0.4f, 0.28f), _landmarkMat, "Base"));
            Layered(UiFactory.Primitive(PrimitiveType.Cube, _landmark, new Vector3(0, 0.55f, 0), new Vector3(0.18f, 0.3f, 0.18f), _landmarkMat, "Middle"));
            Layered(UiFactory.Primitive(PrimitiveType.Cube, _landmark, new Vector3(0, 0.82f, 0), new Vector3(0.09f, 0.24f, 0.09f), _landmarkMat, "Top"));
            Layered(UiFactory.Primitive(PrimitiveType.Cylinder, _landmark, new Vector3(0, 0.97f, 0), new Vector3(0.02f, 0.03f, 0.02f), _landmarkMat, "Spire"));

            _sunTex = DiscTexture(64);
            _sunMat = EmissiveDisc(_sunTex);
            _sun = Layered(UiFactory.Primitive(PrimitiveType.Quad, _stage, Vector3.zero, Vector3.one, _sunMat, "Sun")).transform;

            _moonTex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            _moonMat = EmissiveDisc(_moonTex);
            _moon = Layered(UiFactory.Primitive(PrimitiveType.Quad, _stage, Vector3.zero, Vector3.one, _moonMat, "Moon")).transform;
        }

        static GameObject Layered(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = StageLayer;
            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return go;
        }

        void BuildCamera()
        {
            _picture = new RenderTexture(Width, Height, 24) { name = "Viewfinder", antiAliasing = 4 };
            _picture.Create();

            var go = new GameObject("ViewfinderCamera") { layer = StageLayer };
            go.transform.SetParent(_stage, false);
            _camera = go.AddComponent<Camera>();
            _camera.cullingMask = 1 << StageLayer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.stereoTargetEye = StereoTargetEyeMask.None;
            _camera.targetTexture = _picture;
            _camera.aspect = (float)Width / Height;
            _camera.nearClipPlane = 0.5f;
            _camera.farClipPlane = SkyDistance * 1.5f;

            // Keep the real-scale scene out of the headset view.
            if (Camera.main != null) Camera.main.cullingMask &= ~(1 << StageLayer);
        }

        void BuildWindow(Transform parent)
        {
            _window = new GameObject("ViewfinderWindow").transform;
            _window.SetParent(parent, false);
            var canvas = UiFactory.Canvas(_window, "ViewfinderCanvas", new Vector2(400, 300));
            UiFactory.Panel(canvas, Vector2.zero, new Vector2(400, 300), new Color(0.05f, 0.06f, 0.09f, 0.9f), "Frame");

            var imageGo = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
            imageGo.transform.SetParent(canvas, false);
            var rt = (RectTransform)imageGo.transform;
            rt.anchoredPosition = new Vector2(0, 14);
            rt.sizeDelta = new Vector2(384, 256);
            var raw = imageGo.GetComponent<RawImage>();
            raw.texture = _picture;
            raw.raycastTarget = false;

            // Centre marks, like a camera's focus point.
            UiFactory.Panel(canvas, new Vector2(0, 14), new Vector2(14, 1.5f), new Color(1, 1, 1, 0.6f), "MarkH").raycastTarget = false;
            UiFactory.Panel(canvas, new Vector2(0, 14), new Vector2(1.5f, 14), new Color(1, 1, 1, 0.6f), "MarkV").raycastTarget = false;

            _caption = UiFactory.Label(canvas, new Vector2(0, -132), new Vector2(384, 24), "", 13, TextAnchor.MiddleCenter);
        }

        // ---------------------------------------------------------------- control

        public void Toggle() => SetOpen(!IsOpen);

        public void SetOpen(bool open)
        {
            IsOpen = open;
            if (_window != null) _window.gameObject.SetActive(open);
            if (_camera != null) _camera.enabled = open;
        }

        public void NextLens() => _lens = (_lens + 1) % LensesMm.Length;

        /// <summary>Places the window beside the person, facing them.</summary>
        public void Place(Vector3 head, Vector3 forward, Vector3 right)
        {
            if (_window == null) return;
            _window.position = head + forward * 0.48f + right * 0.52f + Vector3.down * 0.05f;
            _window.rotation = Quaternion.LookRotation(_window.position - head, Vector3.up);
        }

        // ---------------------------------------------------------------- the shot

        /// <summary>Sets up the shot for this landmark, spot and moment.</summary>
        public void UpdateShot(Landmark lm, double standBearing, float distanceM, DateTime utc)
        {
            if (!IsOpen || _camera == null) return;

            float h = lm.HeightMeters;
            _landmark.localScale = new Vector3(h, h, h);

            float a = (float)(standBearing * Mathf.Deg2Rad);
            Vector3 eye = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * distanceM + Vector3.up * EyeHeightM;
            Vector3 target = Vector3.up * h;   // aim at the top of the landmark
            _camera.transform.localPosition = eye;
            _camera.transform.localRotation = Quaternion.LookRotation(target - eye, Vector3.up);
            _camera.fieldOfView = 2f * Mathf.Atan(SensorHalfHeightMm / LensMm) * Mathf.Rad2Deg;
            _ground.localPosition = new Vector3(eye.x, 0, eye.z);

            SkyPosition sun = SunMoonCalculator.Sun(utc, lm.Latitude, lm.Longitude);
            SkyPosition moon = SunMoonCalculator.Moon(utc, lm.Latitude, lm.Longitude);
            float sunAlt = (float)sun.Altitude;

            // Sky and light follow the sun.
            Color sky = sunAlt >= 0f
                ? Color.Lerp(DuskSky, DaySky, Mathf.InverseLerp(0f, 7f, sunAlt))
                : Color.Lerp(NightSky, DuskSky, Mathf.InverseLerp(-12f, 0f, sunAlt));
            sky.a = 1f;
            _camera.backgroundColor = sky;
            float light = Mathf.Lerp(0.12f, 1f, Mathf.InverseLerp(-8f, 10f, sunAlt));
            _landmarkMat.color = new Color(0.80f, 0.77f, 0.70f) * light;
            _groundMat.color = new Color(0.30f, 0.33f, 0.37f) * light;

            Vector3 sunDir = SunMoonCalculator.ToDirection(sun);
            Vector3 moonDir = SunMoonCalculator.ToDirection(moon);

            bool sunUp = sunAlt > -1.5f;
            _sun.gameObject.SetActive(sunUp);
            if (sunUp)
            {
                Color c = Color.Lerp(LowSun, HighSun, Mathf.InverseLerp(0f, 14f, sunAlt));
                _sunMat.SetColor("_EmissionColor", c * 2f);
                PlaceDisc(_sun, eye, sunDir, SunMoonCalculator.SunAngularDiameter(utc), 1f);
            }

            bool moonUp = moon.Altitude > -1.5;
            _moon.gameObject.SetActive(moonUp);
            if (moonUp)
            {
                Quaternion rot = PlaceDisc(_moon, eye, moonDir, SunMoonCalculator.MoonAngularDiameter(utc), 0.98f);
                DrawMoonPhase(SunMoonCalculator.MoonIllumination(utc), rot, sunDir, moonDir);
                float day = Mathf.InverseLerp(-6f, 8f, sunAlt);
                _moonMat.SetColor("_EmissionColor", new Color(0.95f, 0.96f, 1f) * Mathf.Lerp(1.4f, 0.9f, day));
            }

            // How far each body is from the centre of the picture.
            Vector3 aim = (target - eye).normalized;
            string offset = "";
            if (moonUp) offset += $"  ·  moon {OffAxis(aim, moonDir):0.0}° off centre";
            if (sunUp) offset += $"  ·  sun {OffAxis(aim, sunDir):0.0}° off centre";
            _caption.text = $"{LensMm:0} mm  ·  {FormatDistance(distanceM)} from {lm.Name}{offset}";
        }

        /// <summary>Puts a body's disc far along its direction, at its true angular size. Returns its rotation.</summary>
        Quaternion PlaceDisc(Transform disc, Vector3 eye, Vector3 dir, double angularDiameterDeg, float distanceScale)
        {
            float distance = SkyDistance * distanceScale;
            float size = 2f * distance * Mathf.Tan((float)angularDiameterDeg * 0.5f * Mathf.Deg2Rad);
            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
            disc.localPosition = eye + dir * distance;
            disc.localRotation = rot;
            disc.localScale = Vector3.one * size;
            return rot;
        }

        /// <summary>
        /// Redraws the moon texture with the lit side facing the sun. Disc space: x right, y up, z towards
        /// the viewer. The phase angle comes from the illuminated fraction k: cos(phase) = 2k - 1.
        /// </summary>
        void DrawMoonPhase(double illumination, Quaternion moonRot, Vector3 sunDir, Vector3 moonDir)
        {
            float k = Mathf.Clamp01((float)illumination);
            Vector3 toSun = Quaternion.Inverse(moonRot) * (sunDir - moonDir);
            var inPlane = new Vector2(toSun.x, toSun.y);
            if (inPlane.sqrMagnitude < 1e-8f) inPlane = Vector2.right;
            inPlane.Normalize();

            if (Math.Abs(k - _moonPhaseDrawn) < 0.005 && Vector2.Dot(inPlane, _moonLightDrawn) > 0.999f) return;
            _moonPhaseDrawn = k;
            _moonLightDrawn = inPlane;

            float phase = Mathf.Acos(Mathf.Clamp(2f * k - 1f, -1f, 1f));
            var lightDir = new Vector3(inPlane.x * Mathf.Sin(phase), inPlane.y * Mathf.Sin(phase), Mathf.Cos(phase));

            int n = _moonTex.width;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                float r2 = u * u + v * v;
                if (r2 > 1f) { px[y * n + x] = new Color32(0, 0, 0, 0); continue; }
                var normal = new Vector3(u, v, Mathf.Sqrt(1f - r2));
                float lit = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.04f, 0.04f, Vector3.Dot(normal, lightDir)));
                float b = Mathf.Lerp(0.06f, 1f, lit);   // a faint earthshine on the dark side
                byte c = (byte)(255 * b);
                px[y * n + x] = new Color32(c, c, c, 255);
            }
            _moonTex.SetPixels32(px);
            _moonTex.Apply();
        }

        static float OffAxis(Vector3 aim, Vector3 dir) =>
            Mathf.Atan2(Vector3.Cross(aim, dir).magnitude, Vector3.Dot(aim, dir)) * Mathf.Rad2Deg;

        static Texture2D DiscTexture(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                px[y * n + x] = u * u + v * v <= 1f ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>A lit-shader material that shows only its emission, cut to the disc shape by the texture alpha.</summary>
        static Material EmissiveDisc(Texture2D tex)
        {
            var m = UiFactory.MakeMaterial(Color.black);
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", new Color(0, 0, 0, 1));
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_EMISSION");
            m.SetTexture("_EmissionMap", tex);
            m.SetColor("_EmissionColor", Color.white);
            m.SetFloat("_Smoothness", 0f);
            m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            return m;
        }

        static string FormatDistance(float metres) => metres >= 1000 ? $"{metres / 1000:0.0} km" : $"{metres:0} m";

        void OnDestroy()
        {
            if (_picture != null) { _picture.Release(); Destroy(_picture); }
        }
    }
}
