using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace CosmicFrame
{
    /// <summary>
    /// Development test hook. A developer with the headset on a cable can drop a text file named
    /// "cf-cmd.txt" into the app's own files folder; each line is one command. It lets the app be
    /// exercised and checked (sounds, menu, walkthrough) without anyone wearing the headset.
    /// It does nothing unless that file appears. Remove before a store release.
    ///
    /// Commands: place | sfx tap|tick|select|align|expand | menu | guide | next | skipguide |
    /// sfxlevel N | musiclevel N | state
    /// </summary>
    public class DebugCommands : MonoBehaviour
    {
        public TablePlacement placement;
        public HandMenu menu;
        public Walkthrough walkthrough;
        public Music music;

        string _path;
        float _next;

        void Awake() => _path = Path.Combine(Application.persistentDataPath, "cf-cmd.txt");

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.4f;
            if (!File.Exists(_path)) return;
            string text;
            try
            {
                text = File.ReadAllText(_path);
                File.Delete(_path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[CF-Cmd] could not read the command file: " + e.Message);
                return;
            }
            foreach (string line in text.Split('\n'))
            {
                string cmd = line.Trim();
                if (cmd.Length == 0) continue;
                try { Run(cmd); }
                catch (Exception e) { Debug.LogWarning("[CF-Cmd] " + cmd + " failed: " + e.Message); }
            }
        }

        void Run(string cmd)
        {
            string[] p = cmd.Split(' ');
            Debug.Log("[CF-Cmd] " + cmd);
            switch (p[0])
            {
                case "place": if (placement != null) placement.PlaceInFront(); break;
                case "sfx": if (p.Length > 1 && Enum.TryParse(p[1], true, out SfxId id)) Sfx.Play(id); break;
                case "menu": if (menu != null) menu.Toggle(); break;
                case "guide": if (walkthrough != null) walkthrough.Begin(); break;
                case "next": if (walkthrough != null) walkthrough.Next(); break;
                case "skipguide": if (walkthrough != null) walkthrough.Finish(); break;
                case "sfxlevel": if (p.Length > 1 && int.TryParse(p[1], out int s)) { AppSettings.SfxOn = true; AppSettings.SfxLevel = s; } break;
                case "musiclevel": if (p.Length > 1 && int.TryParse(p[1], out int m)) { AppSettings.MusicOn = true; AppSettings.MusicLevel = m; } break;
                case "state": State(); break;
            }
        }

        void State()
        {
            var sb = new StringBuilder("[CF-State] ");
            var listeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude);
            sb.Append("listeners ").Append(listeners.Length).Append(" volume ").Append(AudioListener.volume.ToString("F2")).Append(" pause ").Append(AudioListener.pause);
            var cfg = AudioSettings.GetConfiguration();
            sb.Append(" | output ").Append(cfg.sampleRate).Append(" Hz ").Append(cfg.speakerMode).Append(" dsp ").Append(AudioSettings.dspTime.ToString("F1"));
            var sfx = Sfx.Instance;
            sb.Append(" | sfx ").Append(sfx == null ? "none" : "volume " + sfx.Volume.ToString("F2") + " plays " + sfx.PlayCount + " active " + sfx.isActiveAndEnabled);
            sb.Append(" settings sfx ").Append(AppSettings.SfxOn).Append('/').Append(AppSettings.SfxLevel).Append(" music ").Append(AppSettings.MusicOn).Append('/').Append(AppSettings.MusicLevel);
            if (music != null && music.source != null)
                sb.Append(" | music clip ").Append(music.source.clip != null ? music.source.clip.name + " " + music.source.clip.loadState : "none")
                  .Append(" playing ").Append(music.source.isPlaying).Append(" at ").Append(music.source.time.ToString("F1")).Append(" s volume ").Append(music.source.volume.ToString("F2"));
            sb.Append(" | placed ").Append(placement != null && placement.Spawned).Append(" menu ").Append(menu != null && menu.IsOpen)
              .Append(" guide ").Append(walkthrough != null && walkthrough.Running ? walkthrough.Current.ToString() : "off");
            Debug.Log(sb.ToString());
        }
    }
}
