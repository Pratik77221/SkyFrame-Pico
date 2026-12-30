using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SkyFrame.EditorTools
{
    /// <summary>
    /// Builds Builds/SkyFrame.apk from the scenes enabled in the build settings.
    /// Menu: SkyFrame > Build APK. Command line: -executeMethod SkyFrame.EditorTools.BuildApk.Batch
    /// </summary>
    public static class BuildApk
    {
        const string Output = "Builds/SkyFrame.apk";

        [MenuItem("SkyFrame/Build APK")]
        public static void Menu() => Build();

        public static void Batch() => EditorApplication.Exit(Build() ? 0 : 1);

        /// <summary>Uses Art/AppIcon.png for every Android icon size.</summary>
        static void SetIcon()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/SkyFrame/Art/AppIcon.png");
            if (icon == null) { Debug.LogWarning("[SkyFrame] AppIcon.png not found"); return; }
            foreach (PlatformIconKind kind in PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android))
            {
                PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                foreach (PlatformIcon i in icons)
                    for (int layer = 0; layer < i.maxLayerCount; layer++) i.SetTexture(icon, layer);
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
            }
            AssetDatabase.SaveAssets();
        }

        static bool Build()
        {
            Directory.CreateDirectory("Builds");
            EditorUserBuildSettings.buildAppBundle = false;
            SetIcon();
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = Output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            BuildSummary s = BuildPipeline.BuildPlayer(options).summary;
            Debug.Log($"[SkyFrame] build {s.result}: {Output}, {s.totalSize / 1048576} MB, {s.totalErrors} errors, {s.totalTime}");
            return s.result == BuildResult.Succeeded;
        }
    }
}
