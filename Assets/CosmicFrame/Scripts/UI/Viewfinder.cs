using System;
using CesiumForUnity;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace CosmicFrame
{
    /// <summary>
    /// The shot as the camera would see it: a picture taken from the standing spot at eye height,
    /// aimed at the target, with the sun and moon drawn at their true size and place in the sky.
    ///
    /// A second camera stands on the miniature map and sees only the map's layer. The sun, the moon and
    /// the ground beyond the map are drawn for that camera alone, so nothing of this shows on the table.
    /// The picture is taken a few times a second and only while its window is open.
    /// </summary>
    public class Viewfinder : MonoBehaviour
    {
        [Header("Wiring")]
        public PlanState plan;
        public MapRoot map;
        public AlignmentController alignment;
        public SkyDome dome;
        public Cesium3DTileset tileset;
        public Camera viewCamera;

        [Header("Window")]
        public GameObject window;
        [Tooltip("Panel the window opens in place of (the result card); hidden while the window is open.")]
        public GameObject hideWhileOpen;
        public RawImage image;
        public TMP_Text caption;
        public GameObject messageGroup;
        public TMP_Text message;
        [Tooltip("Shown on the picture when something stands between the standing spot and the target.")]
        public GameObject warning;
        public TMP_Text warningText;
        public Button closeButton;
        public Button[] lensButtons;
        public GameObject[] lensSelected;

        [Header("Lens (35 mm full frame, 36 x 24 mm)")]
        public float[] lensMm = { 24f, 50f, 200f, 600f };
        public int lens = 2;

        [Header("Picture")]
        public int width = 768;
        public int height = 512;
        [Tooltip("Pictures per second while the window is open. A change is always drawn at once.")]
        public float refreshHz = 8f;
        public Material sunMaterial, glowMaterial, moonMaterial, groundMaterial;
        [Tooltip("Drawn over buildings too: light spilling round whatever hides the sun, so its place can still be read.")]
        public Material glareMaterial;
        [Range(0f, 1f)] public float glare = 0.15f;
        public Color daySky = new Color(0.40f, 0.60f, 0.86f);
        public Color duskSky = new Color(0.30f, 0.36f, 0.55f);
        public Color nightSky = new Color(0.015f, 0.022f, 0.05f);
        public Color highSun = new Color(1f, 0.97f, 0.88f);
        public Color lowSun = new Color(1f, 0.58f, 0.26f);
        public Color moonTint = new Color(0.95f, 0.96f, 1f);
        public Color groundColor = new Color(0.30f, 0.33f, 0.37f);

        [Header("Map detail while the window is open")]
        [Tooltip("Asks the map for sharper tiles around the standing spot and around the target.")]
        public bool refineMap = true;
        [Tooltip("Metres of map error allowed per metre of distance from the standing spot (the foreground). Zero leaves the foreground as it is.")]
        public float eyeDetailPerMetre = 0.3f;
        [Tooltip("Metres of map error allowed per metre of distance from the target, beyond the sharp zone around it.")]
        public float targetDetailPerMetre = 0.15f;
        [Tooltip("Map error allowed at the target, in pixels of the picture.")]
        public float targetErrorPixels = 6f;
        [Tooltip("The target is never asked to be sharper than this, in metres.")]
        public float finestErrorM = 2f;

        public bool IsOpen { get; private set; }
        public float LensMm => lensMm[Mathf.Clamp(lens, 0, lensMm.Length - 1)];
        public RenderTexture Picture => _picture;
        /// <summary>Angle between the middle of the picture and the chosen body, in degrees. Zero when the shot is aligned.</summary>
        public float BodyOffAxisDeg { get; private set; }
        /// <summary>True when something on the map stands between the standing spot and the target.</summary>
        public bool Blocked { get; private set; }
        /// <summary>How far in front of the standing spot the view is blocked, in metres.</summary>
        public float BlockedAtM { get; private set; }
        public event Action Changed;

        static readonly RaycastHit[] Hits = new RaycastHit[32];

        const float SensorHalfHeightMm = 12f;
        const int DetailPixels = 128;
        static readonly int LightDirId = Shader.PropertyToID("_LightDirBB");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int TintId = Shader.PropertyToID("_Tint");
        static readonly int MapTintId = Shader.PropertyToID("_CF_MapTint");

        RenderTexture _picture, _detailTarget;
        Camera _eyeDetail, _targetDetail;
        CesiumCameraManager _cameras;
        Mesh _quad;
        MaterialPropertyBlock _block;
        bool _dirty;
        float _nextPicture;

        void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(() => { Sfx.Play(SfxId.Tap); Close(); });
            if (lensButtons != null)
                for (int i = 0; i < lensButtons.Length; i++)
                {
                    int index = i;
                    if (lensButtons[i] != null) lensButtons[i].onClick.AddListener(() => { Sfx.Play(SfxId.Tap); SetLens(index); });
                }
            if (viewCamera != null) viewCamera.enabled = false;
            if (window != null) window.SetActive(false);
        }

        void OnEnable()
        {
            if (alignment != null) alignment.Updated += OnAlignment;
            if (plan != null) plan.Changed += MarkDirty;
        }

        void OnDisable()
        {
            if (alignment != null) alignment.Updated -= OnAlignment;
            if (plan != null) plan.Changed -= MarkDirty;
            Close();
        }

        void OnDestroy()
        {
            Release(ref _picture);
            Release(ref _detailTarget);
        }

        void MarkDirty() => _dirty = true;

        void OnAlignment()
        {
            if (IsOpen && !alignment.HasTarget) Close();   // nothing left to look at
            else _dirty = true;
        }

        public void Toggle()
        {
            if (IsOpen) Close(); else Open();
        }

        public void Open()
        {
            if (IsOpen || alignment == null || !alignment.HasTarget || viewCamera == null) return;
            IsOpen = true;
            if (_picture == null)
            {
                _picture = new RenderTexture(width, height, 32, RenderTextureFormat.Default) { name = "Viewfinder", antiAliasing = 4 };
                _picture.Create();
            }
            viewCamera.targetTexture = _picture;
            if (image != null) image.texture = _picture;
            Ui.Show(hideWhileOpen, false);
            if (window != null) window.SetActive(true);
            ShowLens();
            _dirty = true;
            Changed?.Invoke();
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (viewCamera != null)
            {
                viewCamera.enabled = false;
                viewCamera.targetTexture = null;
            }
            if (image != null) image.texture = null;
            if (window != null) window.SetActive(false);
            Ui.Show(hideWhileOpen, true);
            Refine(false);
            Release(ref _picture);
            Changed?.Invoke();
        }

        /// <summary>Whether the view from the standing spot to the target is blocked, as the alignment worked it out.</summary>
        public bool SightBlocked(out float atM)
        {
            atM = alignment != null ? alignment.BlockedAtM : 0f;
            return alignment != null && alignment.ViewBlocked;
        }

        public void SetLens(int index)
        {
            lens = Mathf.Clamp(index, 0, lensMm.Length - 1);
            ShowLens();
            _dirty = true;
        }

        void ShowLens()
        {
            if (lensSelected == null) return;
            for (int i = 0; i < lensSelected.Length; i++)
                if (lensSelected[i] != null && lensSelected[i].activeSelf != (i == lens)) lensSelected[i].SetActive(i == lens);
        }

        void LateUpdate()
        {
            if (!IsOpen || viewCamera == null || map == null) return;

            AlignmentResult r = alignment.Result;
            bool valid = alignment.HasTarget && r.Valid;
            if (messageGroup != null && messageGroup.activeSelf == valid) messageGroup.SetActive(!valid);
            if (!valid)
            {
                if (viewCamera.enabled) viewCamera.enabled = false;
                Blocked = false;
                if (warning != null && warning.activeSelf) warning.SetActive(false);
                if (message != null && _dirty)
                    message.text = r.BodyAltitudeDeg < 0.3 ? "Below the horizon at this time.\nScrub the timeline." : "No standing spot for this target.";
                if (caption != null && _dirty) caption.text = Mathf.RoundToInt(LensMm) + " mm";
                Refine(false);
                _dirty = false;
                return;
            }

            // The eye of the photographer, on the miniature map.
            Transform mt = map.transform;
            float unit = mt.lossyScale.x;   // world units per metre on site
            Vector3 eyeM = r.StandPointM + Vector3.up * AlignmentSolver.EyeHeightM;
            Vector3 eye = mt.TransformPoint(eyeM), target = mt.TransformPoint(alignment.TargetM);
            Vector3 aim = target - eye;
            if (aim.sqrMagnitude < 1e-12f) return;
            Transform ct = viewCamera.transform;
            ct.SetPositionAndRotation(eye, Quaternion.LookRotation(aim, mt.up));

            float vfov = 2f * Mathf.Atan(SensorHalfHeightMm / LensMm) * Mathf.Rad2Deg;
            float near = 1f * unit, far = 40000f * unit;
            viewCamera.aspect = (float)width / height;
            viewCamera.fieldOfView = vfov;
            viewCamera.nearClipPlane = near;
            viewCamera.farClipPlane = far;
            // The map is a miniature, so the clip planes are far smaller than the editor would accept by hand.
            viewCamera.projectionMatrix = Matrix4x4.Perspective(vfov, viewCamera.aspect, near, far);

            Vector3 bodyDir = mt.TransformDirection(SkyDome.LocalDirection(r.BodyAzimuthDeg, r.BodyAltitudeDeg)).normalized;
            // Measured with the cross product: for angles this small the usual arccosine is too coarse.
            Vector3 aimDir = aim.normalized;
            BodyOffAxisDeg = Mathf.Atan2(Vector3.Cross(aimDir, bodyDir).magnitude, Vector3.Dot(aimDir, bodyDir)) * Mathf.Rad2Deg;

            Refine(refineMap, eye, target, unit, vfov);

            bool due = _dirty || Time.unscaledTime >= _nextPicture;
            if (viewCamera.enabled != due) viewCamera.enabled = due;
            if (!due) return;
            _nextPicture = Time.unscaledTime + 1f / Mathf.Max(0.5f, refreshHz);

            Blocked = alignment.ViewBlocked;
            BlockedAtM = alignment.BlockedAtM;
            if (warning != null && warning.activeSelf != Blocked) warning.SetActive(Blocked);
            if (Blocked && warningText != null)
                warningText.text = alignment.StandUnderRoof ? "Spot is inside a building or under trees" : "View blocked · " + Distance(BlockedAtM) + " ahead";

            DrawSky(mt, eye, eyeM, unit, far);
            if (caption != null)
                caption.text = Mathf.RoundToInt(LensMm) + " mm  ·  " + Distance(r.DistanceM) + " from target"
                    + (alignment.SpotHeld ? "  ·  spot held" : "") + (alignment.StandOutsideDisc ? "  ·  outside the map" : "");
            _dirty = false;
        }

        // ------------------------------------------------------------ sky, sun, moon, ground

        void DrawSky(Transform mt, Vector3 eye, Vector3 eyeM, float unit, float far)
        {
            if (_quad == null) _quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (_block == null) _block = new MaterialPropertyBlock();
            int layer = viewCamera.gameObject.layer;
            Quaternion facing = viewCamera.transform.rotation;

            float sunAlt = (float)dome.Sun.AltitudeDeg;
            float day = Mathf.InverseLerp(-6f, 8f, sunAlt);
            Color sky = sunAlt >= 0f ? Color.Lerp(duskSky, daySky, Mathf.InverseLerp(0f, 7f, sunAlt))
                                     : Color.Lerp(nightSky, duskSky, Mathf.InverseLerp(-12f, 0f, sunAlt));
            sky.a = 1f;
            viewCamera.backgroundColor = sky;

            // Ground beyond the edge of the map, so the horizon is a line and not the end of a disc.
            if (groundMaterial != null)
            {
                Color g = groundColor * Shader.GetGlobalColor(MapTintId);
                g.a = 1f;
                Vector3 centre = mt.TransformPoint(new Vector3(eyeM.x, -0.3f, eyeM.z));
                Draw(groundMaterial, Matrix4x4.TRS(centre, mt.rotation * Quaternion.Euler(90f, 0f, 0f), Vector3.one * (far * 4f)), ColorId, g, layer);
            }

            float distance = far * 0.8f;
            if (sunAlt > -1.5f)
            {
                Vector3 dir = mt.TransformDirection(SkyDome.LocalDirection(dome.Sun.AzimuthDeg, dome.Sun.AltitudeDeg)).normalized;
                float size = 2f * distance * Mathf.Tan((float)dome.Sun.AngularDiameterDeg * 0.5f * Mathf.Deg2Rad);
                Color c = Color.Lerp(lowSun, highSun, Mathf.InverseLerp(0f, 14f, sunAlt));
                Vector3 pos = eye + dir * distance;
                Quaternion rot = Quaternion.LookRotation(dir, viewCamera.transform.up);
                if (glowMaterial != null)
                {
                    Draw(glowMaterial, Matrix4x4.TRS(pos, rot, Vector3.one * (size * 70f)), ColorId, new Color(c.r, c.g, c.b, Mathf.Lerp(0.5f, 0.22f, day)), layer);
                    Draw(glowMaterial, Matrix4x4.TRS(pos, rot, Vector3.one * (size * 7f)), ColorId, new Color(c.r, c.g, c.b, 0.6f), layer);
                }
                if (sunMaterial != null) Draw(sunMaterial, Matrix4x4.TRS(pos, rot, Vector3.one * size), ColorId, c, layer);
                if (glareMaterial != null && glare > 0f && !Blocked)   // through a wall right in front it would only confuse
                    Draw(glareMaterial, Matrix4x4.TRS(pos, rot, Vector3.one * (size * 16f)), ColorId, new Color(c.r, c.g, c.b, glare), layer);
            }

            float moonAlt = (float)dome.Moon.AltitudeDeg;
            if (moonAlt > -1.5f && moonMaterial != null)
            {
                Vector3 dir = mt.TransformDirection(SkyDome.LocalDirection(dome.Moon.AzimuthDeg, dome.Moon.AltitudeDeg)).normalized;
                Vector3 sunDir = mt.TransformDirection(SkyDome.LocalDirection(dome.Sun.AzimuthDeg, dome.Sun.AltitudeDeg)).normalized;
                float size = 2f * distance * Mathf.Tan((float)dome.Moon.AngularDiameterDeg * 0.5f * Mathf.Deg2Rad);
                Vector3 pos = eye + dir * (distance * 0.98f);
                Quaternion rot = Quaternion.LookRotation(dir, viewCamera.transform.up);

                // Phase: the lit side points at the sun (disc space: x right, y up, z towards the viewer).
                float k = Mathf.Clamp01((float)dome.Phase.IlluminatedFraction);
                float phase = Mathf.Acos(Mathf.Clamp(2f * k - 1f, -1f, 1f));
                Vector3 toSun = Quaternion.Inverse(rot) * (sunDir - dir);
                Vector2 inPlane = new Vector2(toSun.x, toSun.y);
                if (inPlane.sqrMagnitude < 1e-8f) inPlane = Vector2.right;
                inPlane.Normalize();

                _block.Clear();
                _block.SetColor(TintId, new Color(moonTint.r, moonTint.g, moonTint.b, Mathf.Lerp(1f, 0.75f, day)));
                _block.SetVector(LightDirId, new Vector3(inPlane.x * Mathf.Sin(phase), inPlane.y * Mathf.Sin(phase), Mathf.Cos(phase)));
                Submit(moonMaterial, Matrix4x4.TRS(pos, rot, Vector3.one * size), layer);
            }
        }

        void Draw(Material material, Matrix4x4 matrix, int colorId, Color color, int layer)
        {
            _block.Clear();
            _block.SetColor(colorId, color);
            Submit(material, matrix, layer);
        }

        void Submit(Material material, Matrix4x4 matrix, int layer)
        {
            var rp = new RenderParams(material)
            {
                camera = viewCamera,
                layer = layer,
                matProps = _block,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderMesh(rp, _quad, 0, matrix);
        }

        // ------------------------------------------------------------ map detail

        /// <summary>
        /// The map loads its detail for the eyes of the person at the table, which is far too coarse for a
        /// picture taken from the ground. While the window is open two stand-in viewpoints ask for more:
        /// one at the standing spot (the foreground) and one close to the target (the subject), each only
        /// as sharp as the picture can show.
        /// </summary>
        void Refine(bool on, Vector3 eye = default, Vector3 target = default, float unit = 1f, float vfov = 30f)
        {
            if (!on || tileset == null)
            {
                if (_cameras != null)
                {
                    if (_eyeDetail != null) _cameras.additionalCameras.Remove(_eyeDetail);
                    if (_targetDetail != null) _cameras.additionalCameras.Remove(_targetDetail);
                }
                return;
            }
            if (_cameras == null) _cameras = CesiumCameraManager.GetOrCreate(tileset.gameObject);
            if (_cameras == null) return;
            if (_detailTarget == null)
            {
                _detailTarget = new RenderTexture(DetailPixels, DetailPixels, 0) { name = "Viewfinder detail" };
                _detailTarget.Create();
            }
            if (_eyeDetail == null) _eyeDetail = DetailCamera("Detail at eye");
            if (_targetDetail == null) _targetDetail = DetailCamera("Detail at target");
            if (!_cameras.additionalCameras.Contains(_targetDetail)) _cameras.additionalCameras.Add(_targetDetail);

            Vector3 aim = target - eye;
            float distanceM = aim.magnitude / Mathf.Max(1e-9f, unit);
            Quaternion look = Quaternion.LookRotation(aim, map.transform.up);

            bool foreground = eyeDetailPerMetre > 0f;
            if (!foreground) _cameras.additionalCameras.Remove(_eyeDetail);
            else if (!_cameras.additionalCameras.Contains(_eyeDetail)) _cameras.additionalCameras.Add(_eyeDetail);
            _eyeDetail.fieldOfView = DetailFov(eyeDetailPerMetre);
            _eyeDetail.transform.SetPositionAndRotation(eye, look);

            // How sharp the target has to be for this lens, and how close a stand-in must be to ask for that.
            float pixelM = 2f * distanceM * Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad) / height;
            float wantedM = Mathf.Max(finestErrorM, pixelM * targetErrorPixels);
            float backM = Mathf.Min(distanceM, wantedM / Mathf.Max(1e-4f, targetDetailPerMetre));
            _targetDetail.fieldOfView = DetailFov(targetDetailPerMetre);
            _targetDetail.transform.SetPositionAndRotation(target - aim.normalized * (backM * unit), look);
        }

        /// <summary>The field of view at which a stand-in allows this much map error per metre of distance.</summary>
        float DetailFov(float perMetre)
        {
            float sse = Mathf.Max(1f, tileset.maximumScreenSpaceError);
            float half = Mathf.Atan(Mathf.Clamp(perMetre * DetailPixels / (2f * sse), 0.005f, 10f));
            return Mathf.Clamp(2f * half * Mathf.Rad2Deg, 1f, 170f);
        }

        Camera DetailCamera(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;            // never draws: the map only reads where it stands and how it looks
            cam.cullingMask = 0;
            cam.clearFlags = CameraClearFlags.Nothing;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.targetTexture = _detailTarget;
            cam.aspect = 1f;
            return cam;
        }

        static void Release(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
            rt = null;
        }

        static string Distance(float metres) => metres >= 1000f ? (metres / 1000f).ToString("F2") + " km" : metres.ToString("F0") + " m";
    }
}
