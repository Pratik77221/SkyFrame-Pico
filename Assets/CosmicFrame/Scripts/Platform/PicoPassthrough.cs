using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using ByteDance.PICO.XR;
#endif

namespace CosmicFrame
{
    /// <summary>
    /// Shows the real room behind the map using PICO video see-through (replaces the Quest version's
    /// Meta passthrough layer). The camera clears to transparent black so the passthrough is visible.
    /// PXR_Manager in the scene re-applies see-through after the app resumes.
    /// </summary>
    public class PicoPassthrough : MonoBehaviour
    {
        public bool enableOnStart = true;

        void Start()
        {
            if (enableOnStart) Enable();
        }

        public static void Enable()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            PXR_Manager.EnableVideoSeeThrough = true;
#endif
        }
    }
}
