using UnityEngine;

namespace CosmicFrame
{
    public enum SfxId { Tap, Tick, Select, Align, Expand }

    /// <summary>
    /// Short, quiet interface sounds. Three rules keep them from startling anyone:
    /// a sound only ever answers something the user just did (nothing chimes by itself while the time
    /// is scrubbed); only one sound plays per moment, the most meaningful one; and ticks are spaced out
    /// so a fast scrub never turns into a buzz.
    /// </summary>
    public class Sfx : MonoBehaviour
    {
        public static Sfx Instance { get; private set; }

        public AudioSource source;
        public AudioClip tap, tick, select, align, expand;
        public PlanState plan;
        public AlignmentController alignment;

        [Header("Levels")]
        [Tooltip("Overall level of every interface sound when the user's sound setting is at full.")]
        [Range(0f, 1f)] public float masterVolume = 1f;

        /// <summary>The level sounds play at right now: the master level times the user's own setting (hand menu).</summary>
        public float Volume => masterVolume * AppSettings.SfxVolume;
        [Range(0f, 1f)] public float tapLevel = 0.8f, tickLevel = 0.6f, selectLevel = 0.9f, alignLevel = 0.9f, expandLevel = 0.8f;

        [Header("Pacing")]
        [Tooltip("One tick for every this many minutes the scrubber passes.")]
        public float tickEveryMinutes = 15f;
        [Tooltip("Shortest time between two ticks, in seconds.")]
        public float tickGap = 0.09f;
        [Tooltip("Shortest time between two sounds of any kind, in seconds.")]
        public float soundGap = 0.06f;

        const int NoBucket = int.MinValue;
        int _tickBucket = NoBucket;
        float _lastRadius = -1f;
        float _lastTickTime = -10f, _lastSoundTime = -10f;
        bool _targetPicked;

        // The sound waiting to be played this frame. A more meaningful one replaces a lesser one.
        bool _pending;
        SfxId _pendingId;
        float _pendingVolume;

        void Awake() => Instance = this;

        void OnEnable()
        {
            if (source != null) source.volume = Volume;
            if (plan != null) plan.Changed += OnPlan;
            if (alignment != null) alignment.TargetPicked += OnTarget;
        }

        void OnDisable()
        {
            if (plan != null) plan.Changed -= OnPlan;
            if (alignment != null) alignment.TargetPicked -= OnTarget;
            _pending = false;
            _targetPicked = false;
        }

        // The answer is not known yet at the moment a target is picked, so the sound is chosen a frame later.
        void OnTarget() => _targetPicked = true;

        void OnPlan()
        {
            int bucket = plan.day * 1000 + Mathf.FloorToInt(plan.minuteOfDay / Mathf.Max(1f, tickEveryMinutes));
            if (_tickBucket != NoBucket && bucket != _tickBucket && Time.unscaledTime - _lastTickTime > tickGap)
            {
                Play(SfxId.Tick);
                _lastTickTime = Time.unscaledTime;
            }
            _tickBucket = bucket;

            if (_lastRadius > 0f && !Mathf.Approximately(_lastRadius, plan.radiusM)) Play(SfxId.Expand);
            _lastRadius = plan.radiusM;
        }

        void LateUpdate()
        {
            if (_targetPicked)
            {
                _targetPicked = false;
                // A soft chime when the pick gives an alignment, the plain confirmation when it does not.
                bool aligned = alignment != null && alignment.HasTarget && alignment.Result.Valid;
                Play(aligned ? SfxId.Align : SfxId.Select);
            }
            if (!_pending) return;
            _pending = false;
            if (source == null) return;
            if (Time.unscaledTime - _lastSoundTime < soundGap && Rank(_pendingId) <= 1) return;   // taps and ticks never pile up
            AudioClip clip = Clip(_pendingId);
            if (clip == null) return;
            float volume = Volume;
            if (volume <= 0f) return;   // sound switched off in the menu
            if (!Mathf.Approximately(source.volume, volume)) source.volume = volume;
            float scale = Mathf.Clamp01(_pendingVolume * Level(_pendingId));
            source.PlayOneShot(clip, scale);
            Debug.Log("[CF-Sfx] " + _pendingId + " at " + (volume * scale).ToString("F2"));
            _lastSoundTime = Time.unscaledTime;
            LastPlayed = _pendingId;
            PlayCount++;
        }

        /// <summary>The last sound that actually played, and how many have played. For tests.</summary>
        public SfxId LastPlayed { get; private set; }
        public int PlayCount { get; private set; }

        /// <summary>Asks for a sound. If several are asked for in the same frame, only the most meaningful plays.</summary>
        public static void Play(SfxId id, float volume = 1f)
        {
            Sfx s = Instance;
            if (s == null || s.source == null || !s.isActiveAndEnabled) return;
            if (s._pending && Rank(id) < Rank(s._pendingId)) return;
            s._pending = true;
            s._pendingId = id;
            s._pendingVolume = volume;
        }

        /// <summary>How much a sound says: a confirmation outranks a tap, a tap outranks a scrub tick.</summary>
        static int Rank(SfxId id) => id switch
        {
            SfxId.Align => 4,
            SfxId.Select => 3,
            SfxId.Expand => 2,
            SfxId.Tap => 1,
            _ => 0
        };

        AudioClip Clip(SfxId id) => id switch
        {
            SfxId.Tap => tap,
            SfxId.Tick => tick,
            SfxId.Select => select,
            SfxId.Align => align,
            _ => expand
        };

        float Level(SfxId id) => id switch
        {
            SfxId.Tap => tapLevel,
            SfxId.Tick => tickLevel,
            SfxId.Select => selectLevel,
            SfxId.Align => alignLevel,
            _ => expandLevel
        };
    }
}
