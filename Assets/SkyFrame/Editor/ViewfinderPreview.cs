using System;
using System.IO;
using SkyFrame.App;
using SkyFrame.Planning;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SkyFrame.EditorTools
{
    /// <summary>
    /// Renders Viewfinder shots to PNG files without a headset or emulator, for checking the feature and
    /// for screenshots. Run from the menu, or in batch mode:
    /// Unity -batchmode -projectPath . -executeMethod SkyFrame.EditorTools.ViewfinderPreview.Render -quit
    /// Writes to Builds/ViewfinderPreview/.
    /// </summary>
    public static class ViewfinderPreview
    {
        [MenuItem("SkyFrame/Render Viewfinder Preview")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "ViewfinderPreview");
            Directory.CreateDirectory(outDir);

            var root = new GameObject("Preview");
            var vf = root.AddComponent<Viewfinder>();
            vf.Build(root.transform);
            vf.SetOpen(true);

            Landmark eiffel = Landmarks.All[0];
            DateTime start = new DateTime(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
            var shots = ShotPlanner.FindShots(Body.Moon, eiffel, start, days: 45, maxResults: 2);
            if (shots.Count == 0) { Debug.LogError("[ViewfinderPreview] No moon shot found"); return; }

            Alignment shot = shots[0];
            Debug.Log($"[ViewfinderPreview] Moon shot {eiffel.ToLocal(shot.Utc):yyyy-MM-dd HH:mm} local, stand {shot.DistanceMeters:0} m at {shot.StandBearing:0}°, {shot.Illumination * 100:0}% lit");

            for (int i = 0; i < Viewfinder.LensesMm.Length; i++)
            {
                vf.SetLens(i);
                vf.UpdateShot(eiffel, shot.StandBearing ?? 0, shot.DistanceMeters ?? 1000, shot.Utc);
                vf.ShotCamera.Render();
                Save(vf.Picture, Path.Combine(outDir, $"eiffel-moon-{Viewfinder.LensesMm[i]:0}mm.png"));
            }
            Debug.Log("[ViewfinderPreview] Wrote previews to " + outDir);

            RenderTimeline(outDir, "timeline-paris-moonshot.png", eiffel, shot.Utc, shots);
            // A southern-hemisphere summer day, to check daylight saving and long days.
            Landmark sydney = Landmarks.All[5];
            RenderTimeline(outDir, "timeline-sydney-summer.png", sydney, new DateTime(2026, 12, 21, 6, 0, 0, DateTimeKind.Utc), null);
        }

        [MenuItem("SkyFrame/Render Timeline Preview")]
        public static void RenderTimelineOnly()
        {
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            string outDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "ViewfinderPreview");
            Directory.CreateDirectory(outDir);
            RenderTimeline(outDir, "timeline-paris-now.png", Landmarks.All[0], DateTime.UtcNow, null);
        }

        /// <summary>Renders the timeline bar on its own with an orthographic camera.</summary>
        static void RenderTimeline(string outDir, string file, Landmark lm, DateTime utc, System.Collections.Generic.IReadOnlyList<Alignment> results)
        {
            var root = new GameObject("TimelinePreview");
            root.transform.position = new Vector3(1000, 0, 0);   // away from anything else in the scene
            var bar = root.AddComponent<TimelineBar>();
            bar.Build(root.transform, _ => { });
            bar.Show(lm, utc, results);

            var camGo = new GameObject("TimelineCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 0.06f;                       // 112 mm tall bar, a little margin
            cam.transform.position = root.transform.position + new Vector3(0, 0, -0.5f);
            cam.transform.rotation = Quaternion.identity;        // looks along +Z at the canvas front
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 2f;
            var rt = new RenderTexture(1500, 310, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.aspect = 1500f / 310f;
            Canvas.ForceUpdateCanvases();
            cam.Render();
            Save(rt, Path.Combine(outDir, file));
            Debug.Log($"[ViewfinderPreview] Timeline {lm.City} {lm.ToLocal(utc):yyyy-MM-dd HH:mm} -> {file}");
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(root);
        }

        static void Save(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
