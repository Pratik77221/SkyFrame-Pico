using UnityEngine;

namespace CosmicFrame
{
    /// <summary>Keeps a label or marker turned towards the viewer, staying upright.</summary>
    public class FaceViewer : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 toCam = cam.transform.position - transform.position;
            if (toCam.sqrMagnitude < 1e-6f) return;
            // Text and quads are read from their -Z side, so +Z points away from the viewer.
            transform.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
        }
    }
}
