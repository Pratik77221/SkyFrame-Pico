using CesiumForUnity;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Keeps the map at full detail right under the standing spot, whatever else is going on.
    ///
    /// The map normally loads only as much detail as a person at the table can see, and at that level
    /// the ground can be several metres off. The viewfinder asks for more around the spot while it is
    /// open, so without this the ground under the spot would rise or drop every time the viewfinder
    /// is opened or closed, and the standing spot with it. A stand-in viewpoint sits at the spot for
    /// as long as there is one; it asks for so little beyond the spot itself that it costs only the
    /// few tiles directly underneath.
    /// </summary>
    public class GroundProbe : MonoBehaviour
    {
        public AlignmentController alignment;
        public MapRoot map;
        public Cesium3DTileset tileset;
        [Tooltip("Metres of map error allowed per metre of distance from the spot. Large on purpose: only the ground right under the spot matters.")]
        public float errorPerMetre = 2f;

        const int Pixels = 64;
        Camera _camera;
        RenderTexture _target;
        CesiumCameraManager _cameras;

        /// <summary>True while the stand-in viewpoint is registered with the map.</summary>
        public bool Active => _cameras != null && _camera != null && _cameras.additionalCameras.Contains(_camera);

        void LateUpdate()
        {
            bool want = alignment != null && map != null && tileset != null && tileset.isActiveAndEnabled
                && alignment.HasTarget && alignment.Result.Valid;
            if (!want)
            {
                Register(false);
                return;
            }
            if (_camera == null) Create();
            Transform mt = map.transform;
            Vector3 eye = mt.TransformPoint(alignment.Result.StandPointM + Vector3.up * AlignmentSolver.EyeHeightM);
            _camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(-mt.up, mt.forward));
            float sse = Mathf.Max(1f, tileset.maximumScreenSpaceError);
            float half = Mathf.Atan(Mathf.Clamp(errorPerMetre * Pixels / (2f * sse), 0.005f, 20f));
            _camera.fieldOfView = Mathf.Clamp(2f * half * Mathf.Rad2Deg, 1f, 170f);
            Register(true);
        }

        void OnDisable() => Register(false);

        void OnDestroy()
        {
            if (_target != null)
            {
                _target.Release();
                Destroy(_target);
            }
        }

        void Create()
        {
            _target = new RenderTexture(Pixels, Pixels, 0) { name = "Ground probe" };
            _target.Create();
            var go = new GameObject("Ground Probe Viewpoint");
            go.transform.SetParent(transform, false);
            _camera = go.AddComponent<Camera>();
            _camera.enabled = false;            // never draws: the map only reads where it is
            _camera.cullingMask = 0;
            _camera.clearFlags = CameraClearFlags.Nothing;
            _camera.stereoTargetEye = StereoTargetEyeMask.None;
            _camera.targetTexture = _target;
            _camera.aspect = 1f;
        }

        void Register(bool on)
        {
            if (on)
            {
                if (_cameras == null) _cameras = CesiumCameraManager.GetOrCreate(tileset.gameObject);
                if (_cameras != null && !_cameras.additionalCameras.Contains(_camera)) _cameras.additionalCameras.Add(_camera);
            }
            else if (_cameras != null && _camera != null)
            {
                _cameras.additionalCameras.Remove(_camera);
            }
        }
    }
}
