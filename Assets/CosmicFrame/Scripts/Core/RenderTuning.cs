using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CosmicFrame
{
    /// <summary>
    /// Rendering settings that can only be set while the app runs.
    ///
    /// Shadow distance: the sun light's shadow map covers the view from the eyes out to this distance, so
    /// the shorter it is, the finer the shadows. The map's buildings are millimetres tall, so the map keeps
    /// it as short as the view allows: just past the far rim of the disc. (A fixed 4 m gave ~9 mm per
    /// shadow texel, which swallowed the buildings' shadows entirely.)
    ///
    /// Display refresh rate and foveated rendering on PICO are set in the PICO XR project settings
    /// (Assets/Resources/PXR_ProjectSetting); this only logs what the headset is running at.
    /// </summary>
    public class RenderTuning : MonoBehaviour
    {
        [Tooltip("The map disc; the shadow distance follows how far its far rim is from the eyes.")]
        public TabletopStage stage;
        [Tooltip("Shadow distance limits, metres. The lower one keeps the map covered when the user leans in; the upper one is the URP asset's own value.")]
        public float minShadowDistance = 0.6f, maxShadowDistance = 4f;
        [Tooltip("Extra shadow distance past the disc's far rim, metres, so the buildings there are still covered.")]
        public float shadowMargin = 0.1f;

        float _nextShadow;

        IEnumerator Start()
        {
            if (!Application.isMobilePlatform) yield break;   // nothing to report in the editor
            // The display reports its rate once the XR session is running, so wait a moment first.
            yield return new WaitForSecondsRealtime(1.5f);
            var displays = new System.Collections.Generic.List<UnityEngine.XR.XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            foreach (var d in displays)
            {
                if (!d.running) continue;
                d.TryGetDisplayRefreshRate(out float now);
                Debug.Log("[CF-Render] display " + now.ToString("F0") + " Hz | eye texture scale "
                    + UnityEngine.XR.XRSettings.eyeTextureResolutionScale.ToString("F2") + " "
                    + UnityEngine.XR.XRSettings.eyeTextureWidth + "x" + UnityEngine.XR.XRSettings.eyeTextureHeight);
            }
        }

        void Update()
        {
            if (Time.unscaledTime < _nextShadow) return;
            _nextShadow = Time.unscaledTime + 0.2f;
            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var cam = Camera.main;
            if (rp == null || cam == null || stage == null) return;
            float rim = stage.discRadius * stage.transform.localScale.x;
            float far = Vector3.Distance(cam.transform.position, stage.transform.position) + rim + shadowMargin;
            float want = Mathf.Clamp(far, minShadowDistance, maxShadowDistance);
            if (Mathf.Abs(rp.shadowDistance - want) > 0.02f) rp.shadowDistance = want;
        }

        /// <summary>The shadow distance in use, for checks.</summary>
        public static float ShadowDistance => GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset rp ? rp.shadowDistance : -1f;
    }
}
