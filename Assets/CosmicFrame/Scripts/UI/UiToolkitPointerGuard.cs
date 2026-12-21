using UnityEngine;
using UnityEngine.UIElements;

namespace CosmicFrame
{
    /// <summary>
    /// Keeps UI Toolkit out of the pointer path.
    ///
    /// Cesium draws its map credits with a UI Toolkit panel, and every such panel registers a raycaster
    /// with the EventSystem. Meta's Interaction SDK sends hand and controller pointers with large ids,
    /// which that raycaster cannot index (IndexOutOfRangeException), and the exception cancels the whole
    /// raycast, so no uGUI panel ever receives a hover or click. The credits are display-only here, so
    /// their raycasters are simply switched off. Panels are recreated now and then, hence the repeat.
    /// </summary>
    public class UiToolkitPointerGuard : MonoBehaviour
    {
        float _next;

        void OnEnable() => Sweep();

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.5f;
            Sweep();
        }

        static void Sweep()
        {
            foreach (var r in FindObjectsByType<PanelRaycaster>(FindObjectsInactive.Exclude))
                if (r.enabled) r.enabled = false;
        }
    }
}
