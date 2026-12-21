using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.U2D;

namespace CosmicFrame.EditorTools
{
    /// <summary>
    /// Render settings for the headset build, in one place so they can be applied again:
    /// full render resolution, no unused lighting work, Meta's recommended OpenXR options, and the
    /// UI kit's sprites packed into one mip-mapped atlas (sharp, stable lines; few draw calls).
    /// Menu: CosmicFrame > Apply Render Settings.
    /// </summary>
    public static class RenderSetup
    {
        const string KitDir = "Assets/CosmicFrame/Art/v2";
        public const string AtlasPath = KitDir + "/UiKit.spriteatlasv2";

        [MenuItem("CosmicFrame/Apply Render Settings")]
        public static void ApplyMenu() => Debug.Log(Apply());

        public static string Apply()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Pipeline());
            sb.AppendLine(OpenXr());
            sb.AppendLine(Atlas());
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>The pipeline asset Android starts with.</summary>
        static UniversalRenderPipelineAsset AndroidPipeline()
        {
            var qs = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
            var per = qs.FindProperty("m_PerPlatformDefaultQuality");
            int level = 0;
            for (int i = 0; i < per.arraySize; i++)
                if (per.GetArrayElementAtIndex(i).FindPropertyRelative("first").stringValue == "Android") level = per.GetArrayElementAtIndex(i).FindPropertyRelative("second").intValue;
            return qs.FindProperty("m_QualitySettings").GetArrayElementAtIndex(level).FindPropertyRelative("customRenderPipeline").objectReferenceValue as UniversalRenderPipelineAsset;
        }

        static string Pipeline()
        {
            var rp = AndroidPipeline();
            if (rp == null) return "no URP asset for Android";
            var so = new SerializedObject(rp);
            // Unity's mobile template renders at 80% and upscales, which is what made the panels soft. 1.0 is the
            // headset's own recommended resolution.
            so.FindProperty("m_RenderScale").floatValue = 1f;
            // The sun light casts the buildings' shadows on the map, so main-light shadows stay on. The model is
            // centimetres tall, so one cascade over the table at high resolution is enough (same as SceneBuilder).
            so.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            so.FindProperty("m_ShadowDistance").floatValue = 4f;
            so.FindProperty("m_MainLightShadowmapResolution").intValue = 2048;
            so.FindProperty("m_ShadowCascadeCount").intValue = 1;
            // No other lights: nothing else in the app is lit.
            so.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
            so.FindProperty("m_AdditionalLightsRenderingMode").intValue = 0;   // Disabled
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);
            return "URP " + rp.name + ": render scale 1.0, MSAA " + rp.msaaSampleCount + "x, main-light shadows on (2048, 4 m, 1 cascade), additional lights off";
        }

        static string OpenXr()
        {
            var sb = new StringBuilder("OpenXR (Android): ");
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { "Assets/XR" }))
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                {
                    if (o == null || o.GetType().Name != "OpenXRSettings" || !o.name.Contains("Android")) continue;
                    var so = new SerializedObject(o);
                    // Meta's OpenXR settings reference: read the head and hand poses with the real display time.
                    var latency = so.FindProperty("m_latencyOptimization");
                    if (latency != null)
                    {
                        int polling = System.Array.FindIndex(latency.enumDisplayNames, n => n.Contains("Input"));
                        if (polling >= 0) latency.enumValueIndex = polling;
                        sb.Append("latency = ").Append(latency.enumDisplayNames[latency.enumValueIndex]).Append("; ");
                    }
                    // Vulkan: do not keep buffer contents nobody reads again.
                    var discards = so.FindProperty("m_optimizeBufferDiscards");
                    if (discards != null) { discards.boolValue = true; sb.Append("optimize buffer discards on; "); }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(o);
                }
            return sb.ToString();
        }

        /// <summary>
        /// The kit's shapes and icons in one texture with mip maps. Mip maps stop thin outlines and small icons
        /// from shimmering when a panel is seen small or at a slant; one texture lets a whole panel draw in a
        /// few calls instead of one per sprite.
        /// </summary>
        static string Atlas()
        {
            if (EditorSettings.spritePackerMode != SpritePackerMode.SpriteAtlasV2) EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;

            // Each sprite keeps its own mip maps too, for wherever it is used outside the atlas.
            foreach (string raw in Directory.GetFiles(KitDir + "/shapes", "*.png").Concat(Directory.GetFiles(KitDir + "/icons", "*.png")))
            {
                var imp = AssetImporter.GetAtPath(raw.Replace('\\', '/')) as TextureImporter;
                if (imp == null) continue;
                if (imp.mipmapEnabled && imp.filterMode == FilterMode.Trilinear && imp.anisoLevel == 4) continue;
                imp.mipmapEnabled = true;
                imp.filterMode = FilterMode.Trilinear;
                imp.anisoLevel = 4;
                imp.SaveAndReimport();
            }

            var folders = new Object[] { AssetDatabase.LoadAssetAtPath<Object>(KitDir + "/shapes"), AssetDatabase.LoadAssetAtPath<Object>(KitDir + "/icons") };
            if (!File.Exists(AtlasPath))
            {
                var asset = new SpriteAtlasAsset();
                asset.Add(folders);
                SpriteAtlasAsset.Save(asset, AtlasPath);
                AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);
            }
            var atlas = AssetImporter.GetAtPath(AtlasPath) as SpriteAtlasImporter;
            if (atlas == null) return "sprite atlas: could not create " + AtlasPath;
            atlas.includeInBuild = true;
            atlas.packingSettings = new SpriteAtlasPackingSettings
            {
                blockOffset = 1, padding = 8, enableRotation = false, enableTightPacking = false, enableAlphaDilation = true
            };
            atlas.textureSettings = new SpriteAtlasTextureSettings
            {
                generateMipMaps = true, filterMode = FilterMode.Trilinear, anisoLevel = 4, sRGB = true, readable = false
            };
            foreach (string platform in new[] { "DefaultTexturePlatform", "Android" })
            {
                var ps = atlas.GetPlatformSettings(platform);
                ps.maxTextureSize = 4096;
                if (platform == "Android")
                {
                    ps.overridden = true;
                    ps.format = TextureImporterFormat.ASTC_4x4;   // the kit is white shapes and soft gradients: clean at 4x4
                }
                else ps.textureCompression = TextureImporterCompression.Uncompressed;
                atlas.SetPlatformSettings(ps);
            }
            atlas.SaveAndReimport();
            SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget);
            var packed = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(AtlasPath);
            return "sprite atlas: " + (packed != null ? packed.spriteCount + " sprites packed" : "saved") + ", mip maps, trilinear, aniso 4";
        }
    }
}
