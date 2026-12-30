using System;
using System.Collections.Generic;
using CesiumForUnity;
using Unity.Mathematics;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Keeps the real 3D map (Cesium tileset) centred on the planned place, resting on the disc,
    /// cut to the disc's circle, and tinted for day or night.
    ///
    /// The map has to stand on the disc: its base level is the lowest ground inside the visible radius.
    /// That level is read at once from the tiles already on the disc, so the map never visibly floats or
    /// sinks, and read again as the tiles refine; such a refinement glides into place.
    /// A newly chosen place stays hidden until its level is known, then fades in.
    /// </summary>
    [ExecuteAlways]
    public class MapTiles : MonoBehaviour
    {
        public PlanState plan;
        public TabletopStage stage;
        public SkyDome dome;
        public CesiumGeoreference georeference;
        public Cesium3DTileset tileset;
        [Tooltip("Stand-in town shown until real tiles arrive.")]
        public GameObject placeholder;
        [Tooltip("Shown over the disc while a newly chosen place is still loading and hidden.")]
        public GameObject loadingLabel;
        public Color nightTint = new Color(0.34f, 0.40f, 0.58f, 1f);
        [Tooltip("Map detail: lower is sharper and heavier. Measured in screen pixels, so a headset needs a larger number than the editor.")]
        public float editorScreenSpaceError = 3f;
        public float headsetScreenSpaceError = 15f;
        [Tooltip("Up to this map size (stage scale) the map gets sharper as it grows. Beyond it the same tiles are simply shown larger, so an enlarged map costs no more to draw than a normal one. Without this, a map at 1.75x loads about three times the tiles and triangles.")]
        public float fullDetailScale = 1f;

        [Header("Settling")]
        [Tooltip("How long a correction of the base level takes to glide into place, in seconds.")]
        public float glideSeconds = 0.6f;
        [Tooltip("How long a new place takes to fade in once its base level is known, in seconds.")]
        public float revealSeconds = 0.5f;
        [Tooltip("If the base level cannot be measured, the map is shown anyway after this long.")]
        public float giveUpSeconds = 8f;

        static readonly int WorldToStageId = Shader.PropertyToID("_CF_WorldToStage");
        static readonly int DiscRadiusId = Shader.PropertyToID("_CF_DiscRadius");
        static readonly int MapTintId = Shader.PropertyToID("_CF_MapTint");
        static readonly int BaseClipId = Shader.PropertyToID("_CF_BaseClip");
        static readonly int RevealId = Shader.PropertyToID("_CF_MapReveal");
        static readonly RaycastHit[] Hits = new RaycastHit[32];
        // Ground is read from this far above the current base down to this far below it, in metres.
        const float RayTopM = 12000f;

        double _lat = double.NaN, _lon = double.NaN, _height = double.NaN;
        double _sampledLat = double.NaN, _sampledLon = double.NaN;
        float _sampledRadius = float.NaN, _quickRadius = float.NaN;
        bool _sampling;
        bool _baseKnown;          // the base level for this place has been measured (or estimated)
        float _glide, _glideVelocity;   // metres the map is still held away from its final level
        float _reveal;            // 0 hidden .. 1 fully shown
        float _nextQuick, _nextSettle, _tilesSince = -1f, _placeChangedAt;
        bool _quickFailed;        // the loaded tiles could not be read, so heights are sampled instead

        /// <summary>True once real map tiles are on the disc.</summary>
        public bool HasTiles => tileset != null && tileset.isActiveAndEnabled && tileset.transform.childCount > 0;

        /// <summary>True once the map stands at a measured base level.</summary>
        public bool BaseKnown => _baseKnown;

        void OnEnable()
        {
            if (plan != null) plan.Changed += ApplyOrigin;
            ApplyOrigin();
            if (Application.isPlaying && tileset != null)
                tileset.maximumScreenSpaceError = DetailFor(stage != null ? stage.transform.localScale.x : 1f);
        }

        float _detailScale = -1f, _detailScaleSince;

        /// <summary>The map detail setting for a map of this size: the platform's value, relaxed in step with the map once it is larger than fullDetailScale.</summary>
        public float DetailFor(float scale)
        {
            float basis = Application.isMobilePlatform ? headsetScreenSpaceError : editorScreenSpaceError;
            return basis * Mathf.Max(1f, scale / Mathf.Max(0.1f, fullDetailScale));
        }

        /// <summary>Follows the map's size, but only once a resize has come to rest, so tiles are not swapped all the way through a pinch.</summary>
        void TuneDetail()
        {
            if (tileset == null || stage == null) return;
            float scale = stage.transform.localScale.x;
            if (!Mathf.Approximately(scale, _detailScale))
            {
                _detailScale = scale;
                _detailScaleSince = Time.unscaledTime;
            }
            if (Time.unscaledTime - _detailScaleSince < 0.35f) return;
            float want = DetailFor(scale);
            if (Mathf.Abs(want - tileset.maximumScreenSpaceError) > 0.02f * want) tileset.maximumScreenSpaceError = want;
        }

        void OnDisable()
        {
            if (plan != null) plan.Changed -= ApplyOrigin;
        }

        void ApplyOrigin()
        {
            if (plan == null || georeference == null) return;
            if (plan.latitude == _lat && plan.longitude == _lon && plan.groundHeightM == _height) return;
            if (plan.latitude != _lat || plan.longitude != _lon)
            {
                // A new place: its base level is unknown again, so it stays hidden until measured.
                _baseKnown = false;
                _reveal = 0f;            // at once: its first coarse tiles would show through a fade-out
                _glide = _glideVelocity = 0f;
                _quickRadius = float.NaN;
                _placeChangedAt = Time.unscaledTime;
                _tilesSince = -1f;
                _quickFailed = false;
            }
            _lat = plan.latitude; _lon = plan.longitude; _height = plan.groundHeightM;
            georeference.Initialize(); // safe to repeat; the origin cannot be set before it
            georeference.SetOriginLongitudeLatitudeHeight(_lon, _lat, _height);
        }

        void LateUpdate()
        {
            if (stage != null)
            {
                Shader.SetGlobalMatrix(WorldToStageId, stage.transform.worldToLocalMatrix);
                Shader.SetGlobalFloat(DiscRadiusId, stage.discRadius);
            }
            float day = dome != null && Application.isPlaying ? Mathf.InverseLerp(-6f, 4f, (float)dome.Sun.AltitudeDeg) : 1f;
            Shader.SetGlobalColor(MapTintId, Color.Lerp(nightTint, Color.white, day));

            if (!Application.isPlaying)
            {
                if (loadingLabel != null && loadingLabel.activeSelf) loadingLabel.SetActive(false);
                Shader.SetGlobalFloat(BaseClipId, -1000f);
                Shader.SetGlobalFloat(RevealId, 1f);
                return;
            }

            TuneDetail();
            bool tiles = HasTiles;
            if (placeholder != null && placeholder.activeSelf == tiles) placeholder.SetActive(!tiles);
            if (tiles && plan != null)
            {
                if (_tilesSince < 0f) _tilesSince = Time.unscaledTime;

                // The base follows the ground that is actually on the disc. Read at once for a new place and
                // whenever the radius changes; read again now and then, because the ground keeps refining
                // while tiles stream in (often, then rarely once loading has finished).
                float now = Time.unscaledTime;
                bool changed = !_baseKnown || plan.radiusM != _quickRadius;
                bool settle = _baseKnown && now >= _nextSettle;
                if ((changed || settle) && now >= _nextQuick)
                {
                    _nextQuick = now + 0.15f;
                    float progress = tileset.ComputeLoadProgress();
                    // A new place is read only once most of it has arrived: its first coarse tiles are tens of
                    // metres off, and for a moment the previous place's tiles are still around.
                    bool newPlace = !_baseKnown;
                    bool waitedLong = now - _placeChangedAt > giveUpSeconds;
                    if (newPlace && !waitedLong && (progress < 90f || now - _placeChangedAt < 1f))
                    {
                        // keep waiting, hidden
                    }
                    else if (QuickBase(out double ground))
                    {
                        _quickRadius = plan.radiusM;
                        _baseKnown = true;
                        // A change the eye cannot follow (hidden map, or the scale jumping) applies at once; a later
                        // refinement glides.
                        MoveBase(ground, !changed);
                        _nextSettle = now + (progress < 99.5f ? 1.5f : 6f);
                    }
                    else if (newPlace && waitedLong)
                    {
                        _baseKnown = true;       // no colliders to read: show the map and fall back to sampling
                        _quickFailed = true;
                    }
                }

                // Fallback only: exact heights from the most detailed data, when the tiles cannot be read directly.
                if (_quickFailed && !_sampling && (plan.latitude != _sampledLat || plan.longitude != _sampledLon || plan.radiusM != _sampledRadius))
                    SampleGround();
            }

            // Ease out whatever correction is still held back.
            if (_glide != 0f)
            {
                _glide = Mathf.SmoothDamp(_glide, 0f, ref _glideVelocity, glideSeconds * 0.3f);
                if (Mathf.Abs(_glide) < 0.02f) _glide = _glideVelocity = 0f;
            }
            if (georeference != null) georeference.transform.localPosition = new Vector3(0f, _glide, 0f);

            if (loadingLabel != null && loadingLabel.activeSelf == _baseKnown) loadingLabel.SetActive(!_baseKnown);
            _reveal = Mathf.MoveTowards(_reveal, _baseKnown ? 1f : 0f, Time.deltaTime / Mathf.Max(0.05f, revealSeconds));
            Shader.SetGlobalFloat(RevealId, _reveal);
            // Once the base level is known, anything still below the base (tile skirts, a stray dip) is cut away.
            Shader.SetGlobalFloat(BaseClipId, _baseKnown ? -0.0015f : -1000f);
        }

        /// <summary>
        /// Moves the base level. With <paramref name="glide"/> the map keeps its place for the eye and then
        /// eases to the new level instead of jumping.
        /// </summary>
        void MoveBase(double ground, bool glide)
        {
            double delta = ground - plan.groundHeightM;
            // Smaller than the eye can see on the disc (about a millimetre): leave the map alone.
            if (Math.Abs(delta) <= Math.Max(0.75, plan.radiusM * 0.002)) return;
            if (glide) _glide = Mathf.Clamp(_glide + (float)delta, -plan.radiusM, plan.radiusM);
            plan.SetGroundHeight(ground);
        }

        /// <summary>
        /// Lowest ground on the visible disc, read from the tiles that are already loaded (their colliders).
        /// Instant, so the map can be put at the right level in the same frame as a radius change.
        /// </summary>
        bool QuickBase(out double ground)
        {
            ground = 0;
            Transform map = georeference != null ? georeference.transform.parent : null;
            if (map == null || tileset == null) return false;
            Physics.SyncTransforms();   // the map may have been rescaled this very frame

            const int n = 128;
            float scale = map.lossyScale.y, radius = plan.radiusM * 0.95f;
            // Tiles much larger than the disc are the first, Earth-scale levels: their surface can be kilometres
            // off, so they are not read. Only tiles of about the disc's size or finer set the base.
            float coarseM = Mathf.Max(10f * plan.radiusM, 5000f);
            var lows = new List<float>(n);
            for (int i = 0; i < n; i++)
            {
                float angle = i * 2.39996f, r = radius * Mathf.Sqrt((i + 0.5f) / n);
                // From well above the highest ground to well below the lowest, measured from the current base, so a
                // base that is still far off (a first reading from coarse tiles, an old saved plan) is found again.
                Vector3 origin = map.TransformPoint(new Vector3(Mathf.Cos(angle) * r, RayTopM, Mathf.Sin(angle) * r));
                int count = Physics.RaycastNonAlloc(origin, -map.up, Hits, 2f * RayTopM * scale, ~0, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue, y = 0f;
                for (int h = 0; h < count; h++)
                {
                    if (Hits[h].distance >= nearest || !Hits[h].collider.transform.IsChildOf(tileset.transform)) continue;
                    Vector3 size = Hits[h].collider.bounds.size;
                    if (Mathf.Max(size.x, size.z) > coarseM * scale) continue;
                    nearest = Hits[h].distance;
                    y = map.InverseTransformPoint(Hits[h].point).y - _glide;
                }
                if (nearest < float.MaxValue) lows.Add(y);
            }
            if (lows.Count < 12) return false;
            lows.Sort();
            ground = plan.groundHeightM + lows[1];   // one stray low reading is skipped
            return true;
        }

        /// <summary>
        /// Finds the lowest ground on the visible disc from the most detailed data and makes that the base
        /// level, so the whole map stands on the disc and nothing hangs below it. Sampled across the full
        /// radius, and again whenever the place or the radius changes.
        /// </summary>
        async void SampleGround()
        {
            _sampling = true;
            double lat = plan.latitude, lon = plan.longitude;
            float radius = plan.radiusM;
            try
            {
                var pts = new List<double3> { new double3(lon, lat, 0) };
                double mPerDegLat = 111320.0, mPerDegLon = 111320.0 * Math.Cos(lat * Math.PI / 180.0);
                float[] rings = { 0.3f, 0.6f, 0.9f };
                int[] counts = { 8, 10, 12 };
                for (int r = 0; r < rings.Length; r++)
                    for (int i = 0; i < counts[r]; i++)
                    {
                        double a = (i + 0.5 * r) * 2.0 * Math.PI / counts[r];
                        double d = rings[r] * radius;
                        pts.Add(new double3(lon + Math.Sin(a) * d / mPerDegLon, lat + Math.Cos(a) * d / mPerDegLat, 0));
                    }
                CesiumSampleHeightResult result = await tileset.SampleHeightMostDetailed(pts.ToArray());
                if (this == null) return;
                _sampledLat = lat; _sampledLon = lon; _sampledRadius = radius;   // also when nothing came back: no retry every frame
                if (result == null || result.sampleSuccess == null) return;
                var heights = new List<double>();
                for (int i = 0; i < result.sampleSuccess.Length; i++)
                    if (result.sampleSuccess[i]) heights.Add(result.longitudeLatitudeHeightPositions[i].z);
                if (heights.Count == 0) return;
                heights.Sort();
                // The lowest ground wins; with enough samples one stray low reading is skipped.
                double ground = heights[heights.Count >= 8 ? 1 : 0];
                _sampledLat = lat; _sampledLon = lon; _sampledRadius = radius;
                if (plan.latitude == lat && plan.longitude == lon && plan.radiusM == radius)
                {
                    bool visible = _baseKnown && _reveal > 0.5f;
                    _baseKnown = true;
                    MoveBase(ground, visible);   // a correction the user can see glides; an unseen one just applies
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CosmicFrame] Ground height sampling failed: " + e.Message);
                _sampledLat = lat; _sampledLon = lon; _sampledRadius = radius;
                _baseKnown = true;
            }
            finally
            {
                _sampling = false;
            }
        }
    }
}
