using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Quiet background music. It starts once the map has been placed, loops, and follows the music
    /// level from the hand menu, always fading and never jumping.
    /// </summary>
    public class Music : MonoBehaviour
    {
        public AudioSource source;
        public TablePlacement placement;
        [Tooltip("Level of the music when the music setting is at full.")]
        [Range(0f, 1f)] public float fullVolume = 0.6f;
        [Tooltip("Seconds for a fade.")]
        public float fadeSeconds = 1.5f;

        /// <summary>The level the music is fading towards, 0..1.</summary>
        public float Target { get; private set; }

        void Update()
        {
            if (source == null || source.clip == null) return;
            bool placed = placement == null || placement.Spawned;
            Target = placed ? fullVolume * AppSettings.MusicVolume : 0f;
            float step = (fadeSeconds > 0f ? fullVolume / fadeSeconds : 10f) * Time.unscaledDeltaTime;
            source.volume = Mathf.MoveTowards(source.volume, Target, step);
            if (Target > 0f && !source.isPlaying) source.Play();
            else if (Target <= 0f && source.volume <= 0.0001f && source.isPlaying) source.Pause();
        }
    }
}
