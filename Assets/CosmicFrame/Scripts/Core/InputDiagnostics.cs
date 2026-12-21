using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem.XR;

namespace CosmicFrame
{
    /// <summary>
    /// Development readout: shows whether hands and controllers are reaching the app and whether the
    /// fingertips are on the panels. Also written to the device log with the tag text "[CF-Input]".
    /// (PICO version: hands from XR Hands, controllers from the Input System, panel pointers from
    /// SpatialUiPointer.)
    /// </summary>
    public class InputDiagnostics : MonoBehaviour
    {
        public Hand handA, handB;
        public TMP_Text label;

        SpatialUiPointer[] _pointers;
        float _nextLabel, _nextLog;
        readonly StringBuilder _sb = new StringBuilder();

        void Start()
        {
            _pointers = FindObjectsByType<SpatialUiPointer>(FindObjectsInactive.Include);
        }

        void Update()
        {
            if (Time.unscaledTime < _nextLabel) return;
            _nextLabel = Time.unscaledTime + 0.4f;

            _sb.Clear();
            _sb.Append("Hands ").Append(HandState(handA)).Append(' ').Append(HandState(handB));
            _sb.Append("  Controllers L ").Append(XRController.leftHand != null ? "on" : "off")
               .Append(" R ").Append(XRController.rightHand != null ? "on" : "off");
            _sb.Append("  Hand subsystem ").Append(Hand.Subsystem != null ? "running" : "off");
            _sb.Append('\n');

            int pressing = 0, on = 0;
            foreach (var p in _pointers)
            {
                if (p == null || !p.isActiveAndEnabled) continue;
                on++;
                if (p.PressingPanel) pressing++;
            }
            _sb.Append("Panel pointers ").Append(on).Append('/').Append(_pointers.Length)
               .Append("  pressing ").Append(pressing)
               .Append("  fingertip at a panel ").Append(SpatialUiPointer.AnyFingertipOnPanel ? "yes" : "no");

            string text = _sb.ToString();
            if (label != null) label.text = text;
            if (Time.unscaledTime >= _nextLog)
            {
                _nextLog = Time.unscaledTime + 2f;
                Debug.Log("[CF-Input] " + text.Replace('\n', ' '));
            }
        }

        static string HandState(Hand h)
        {
            if (h == null) return "none";
            if (!h.IsConnected) return "off";
            return h.IsTrackedDataValid ? (h.IsHighConfidence ? "tracked" : "low") : "lost";
        }
    }
}
