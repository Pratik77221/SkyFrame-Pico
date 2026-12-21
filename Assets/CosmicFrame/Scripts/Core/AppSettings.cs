using System;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Settings chosen by the user and kept between sessions: sound and music levels, and whether
    /// the walkthrough has been seen. Changed from the hand menu.
    /// </summary>
    public static class AppSettings
    {
        public const int MaxLevel = 10;
        const string KSfxOn = "cf.sfx.on", KSfxLevel = "cf.sfx.level", KMusicOn = "cf.music.on", KMusicLevel = "cf.music.level",
            KTutorial = "cf.tutorial.done";

        /// <summary>Raised whenever a setting changes.</summary>
        public static event Action Changed;

        public static bool SfxOn { get => PlayerPrefs.GetInt(KSfxOn, 1) == 1; set => SetInt(KSfxOn, value ? 1 : 0); }
        public static int SfxLevel { get => PlayerPrefs.GetInt(KSfxLevel, 8); set => SetInt(KSfxLevel, Mathf.Clamp(value, 0, MaxLevel)); }
        public static bool MusicOn { get => PlayerPrefs.GetInt(KMusicOn, 1) == 1; set => SetInt(KMusicOn, value ? 1 : 0); }
        public static int MusicLevel { get => PlayerPrefs.GetInt(KMusicLevel, 5); set => SetInt(KMusicLevel, Mathf.Clamp(value, 0, MaxLevel)); }
        public static bool TutorialDone { get => PlayerPrefs.GetInt(KTutorial, 0) == 1; set => SetInt(KTutorial, value ? 1 : 0); }

        /// <summary>0 when switched off, otherwise the chosen level as 0..1.</summary>
        public static float SfxVolume => SfxOn ? SfxLevel / (float)MaxLevel : 0f;
        public static float MusicVolume => MusicOn ? MusicLevel / (float)MaxLevel : 0f;

        static void SetInt(string key, int value)
        {
            if (PlayerPrefs.GetInt(key, int.MinValue) == value) return;
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
