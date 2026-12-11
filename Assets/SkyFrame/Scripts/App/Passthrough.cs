using ByteDance.PICO.XR;
using UnityEngine;

namespace SkyFrame.App
{
    /// <summary>
    /// Shows the real room behind the planner using PICO video see-through (VST).
    /// The camera clears to transparent black so the passthrough layer is visible.
    /// </summary>
    public static class Passthrough
    {
        public static void TryEnable()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0, 0, 0, 0);
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            // PXR_Manager (already in the scene from the PICOXR template) re-applies this on resume.
            PXR_Manager.EnableVideoSeeThrough = true;
#endif
        }
    }
}
