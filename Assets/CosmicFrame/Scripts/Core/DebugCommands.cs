using System;
using System.Collections;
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
    /// sfxlevel N | musiclevel N | state | paris | time MINUTES | date Y M D | sun | target | view | tour |
        /// stage DISTANCE BELOW_EYES SCALE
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
                case "paris": One<PlanState>().SetPlace("Eiffel Tower, Paris", 48.8584, 2.2945, 0, 1f, "Europe/Paris"); break;
                case "time": if (p.Length > 1 && float.TryParse(p[1], out float minute)) One<PlanState>().SetMinuteOfDay(minute); break;
                case "date":
                    One<PlanState>().SetDate(int.Parse(p[1]), int.Parse(p[2]), int.Parse(p[3]));
                    Debug.Log("[CF-Date] " + p[1] + "-" + p[2] + "-" + p[3] + " UTC offset " + One<PlanState>().utcOffsetHours);
                    break;
                case "sun": One<AlignmentController>().SetBody(SkyBody.Sun); break;
                case "target": Target(); break;
                case "view": One<Viewfinder>().Open(); break;
                case "stage": Stage(float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3]), p.Length > 4 ? float.Parse(p[4]) : 0f, p.Length > 5 ? float.Parse(p[5]) : 0f); break;
                case "moon": One<AlignmentController>().SetBody(SkyBody.Moon); break;
                case "lens": One<Viewfinder>().SetLens(int.Parse(p[1])); break;
                case "closeview": One<Viewfinder>().Close(); break;
                case "calendar": One<DatePicker>().Open(); break;
                case "browse": One<DatePicker>().Browse(int.Parse(p[1])); break;
                case "closecalendar": One<DatePicker>().Close(); break;
                case "press": Press(One<PlacePicker>(), cmd.Substring(6)); break;
                case "sweep": StartCoroutine(Sweep(One<PlanState>(), float.Parse(p[1]), float.Parse(p[2]), float.Parse(p[3]))); break;
                case "tour": StopAllCoroutines(); StartCoroutine(Tour()); break;
            }
        }

        static T One<T>() where T : UnityEngine.Object => FindAnyObjectByType<T>(FindObjectsInactive.Include);

        // Frames the map for a recording: metres ahead of the eyes, metres below them, the map size, metres to the right and degrees of turn.
        static void Stage(float ahead, float below, float scale, float right, float turn)
        {
            Transform head = Camera.main.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            One<TabletopStage>().PlaceManually(head.position + fwd * ahead + side * right + Vector3.down * below, Quaternion.AngleAxis(turn, Vector3.up) * fwd, scale);
        }
        // A hands-free demonstration for screen recordings. It only calls what the panels and gestures call.
        IEnumerator Tour()
        {
            var plan = One<PlanState>();
            var align = One<AlignmentController>();
            var view = One<Viewfinder>();
            var calendar = One<DatePicker>();
            var places = One<PlacePicker>();
            float began = Time.unscaledTime;
            int frames = Time.frameCount;

            Step("sun path");
            align.SetBody(SkyBody.Sun);
            yield return Sweep(plan, 570f, 960f, 9f);

            Step("target");
            yield return PickTarget(align);
            yield return new WaitForSecondsRealtime(4f);
            yield return Sweep(plan, 960f, 900f, 4f);
            yield return new WaitForSecondsRealtime(1.5f);

            Step("viewfinder");
            view.SetLens(1);
            view.Open();
            yield return new WaitForSecondsRealtime(3f);
            view.SetLens(2);
            yield return new WaitForSecondsRealtime(4f);
            view.Close();
            yield return new WaitForSecondsRealtime(1f);

            Step("calendar");
            calendar.Open();
            yield return new WaitForSecondsRealtime(2f);
            calendar.Browse(1);
            yield return new WaitForSecondsRealtime(2.5f);
            calendar.Close();
            yield return new WaitForSecondsRealtime(0.7f);

            Step("second place");
            Press(places, "Big Ben");
            yield return new WaitForSecondsRealtime(6f);

            Step("moon");
            align.SetBody(SkyBody.Moon);
            yield return Sweep(plan, 900f, 1380f, 8f);

            Step("third place");
            Press(places, "Empire State");
            align.SetBody(SkyBody.Sun);
            yield return Sweep(plan, 1380f, 900f, 3f);
            yield return new WaitForSecondsRealtime(3f);
            yield return PickTarget(align);
            yield return new WaitForSecondsRealtime(5f);

            float took = Time.unscaledTime - began;
            Debug.Log("[CF-Tour] done in " + took.ToString("F0") + " s at " + ((Time.frameCount - frames) / took).ToString("F0") + " frames a second");
        }

        static void Step(string name) => Debug.Log("[CF-Tour] " + name);

        static void Press(PlacePicker places, string label)
        {
            for (int i = 0; i < places.presets.Length && i < places.buttons.Length; i++)
                if (places.presets[i].label == label) { places.buttons[i].onClick.Invoke(); return; }
            Debug.LogWarning("[CF-Tour] no place button called " + label);
        }

        // The map may still be streaming in, so ask again until something stands at the centre.
        IEnumerator PickTarget(AlignmentController align)
        {
            for (int i = 0; i < 8 && !align.HasTarget; i++)
            {
                Target();
                if (!align.HasTarget) yield return new WaitForSecondsRealtime(1f);
            }
        }

        static IEnumerator Sweep(PlanState plan, float from, float to, float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                plan.SetMinuteOfDay(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds)));
                yield return null;
            }
            plan.SetMinuteOfDay(to);
        }
        // Picks the top of whatever stands at the middle of the map.
        void Target()
        {
            var surface = One<MapSurface>();
            var a = One<AlignmentController>();
            if (!surface.Top(surface.mapRoot.position, out Vector3 top)) { Debug.Log("[CF-Target] no map surface at the centre yet"); return; }
            a.SetTargetWorld(top);
            Debug.Log("[CF-Target] height " + a.TargetM.y.ToString("F0") + " m, aligned " + a.Result.Valid + ", distance " + a.Result.DistanceM.ToString("F0")
                + " m, blocked " + a.ViewBlocked + ", inside a building " + a.StandUnderRoof);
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
