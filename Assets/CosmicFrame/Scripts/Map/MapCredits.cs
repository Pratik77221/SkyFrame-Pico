using System.Collections;
using System.Reflection;
using System.Text;
using CesiumForUnity;
using TMPro;
using UnityEngine;
using UnityEngine.UIElements;

namespace CosmicFrame
{
    /// <summary>
    /// Map providers require their attribution to stay visible. Cesium draws it as a flat screen
    /// overlay, which a headset never shows, so it is redirected into a texture.
    ///
    /// Through Cesium ion the credits carry logos, so that texture is shown on a strip under the timeline.
    /// Direct from Google they are plain words, so they are written as a slim footer under the
    /// Move map / Map radius row instead: "Google Maps" followed by the data providers of the tiles on
    /// show (both are Google's rule). PanelLayout puts the footer there and gives it the row's width.
    /// </summary>
    public class MapCredits : MonoBehaviour
    {
        public Renderer strip;
        public int width = 640, height = 64;
        [Tooltip("Google Maps key. With a key the map comes from Google directly and the credits are a slim footer.")]
        public MapKeys keys;
        [Tooltip("The written credits used while the map comes from Google directly.")]
        public TMP_Text line;
        [Tooltip("Height of the slim footer, in metres. Its width follows the row it sits under.")]
        public float directHeight = 0.017f;
        [Tooltip("World size of one unit of the written credits (their font size is in these units).")]
        public float lineUnit = 0.001f;

        RenderTexture _rt;
        PanelSettings _settings;
        Texture2D _clear;
        bool _fallback;

        /// <summary>True when the credits are the slim line (map direct from Google).</summary>
        public bool Direct => keys != null && keys.HasGoogle && line != null && !_fallback;

        IEnumerator Start()
        {
            if (strip != null) strip.enabled = false;
            if (line != null) line.gameObject.SetActive(false);
            UIDocument doc = null;
            CesiumCreditSystem system = null;
            while (doc == null || doc.panelSettings == null)
            {
                yield return new WaitForSeconds(0.5f);
                // The default credit system is hidden from scene searches, so ask Cesium for it once a tileset is live.
                var tileset = FindAnyObjectByType<Cesium3DTileset>();
                if (tileset == null) continue;
                system = CesiumCreditSystem.GetDefaultCreditSystem();
                if (system != null) doc = system.GetComponent<UIDocument>();
            }

            // Either way Cesium's own overlay goes into a texture, so it never lands on the flat screen.
            _rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) { name = "MapCredits" };
            _settings = Instantiate(doc.panelSettings);
            _settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _settings.scale = 1f;
            _settings.targetTexture = _rt;
            _settings.clearColor = true;
            _settings.colorClearValue = new Color(0f, 0f, 0f, 0f);
            doc.panelSettings = _settings;

            ShowOnStrip(Direct ? (Texture)Clear() : _rt);
            Ready = true;
            if (Direct) StartCoroutine(WriteLine(system));
        }

        /// <summary>True once the attribution is being drawn.</summary>
        public bool Ready { get; private set; }

        void ShowOnStrip(Texture texture)
        {
            if (strip == null) return;
            var block = new MaterialPropertyBlock();
            block.SetTexture("_MainTex", texture);
            strip.SetPropertyBlock(block);
            strip.enabled = true;
        }

        Texture2D Clear()
        {
            if (_clear != null) return _clear;
            _clear = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "MapCreditsClear" };
            _clear.SetPixels32(new Color32[4]);
            _clear.Apply();
            return _clear;
        }

        IEnumerator WriteLine(CesiumCreditSystem system)
        {
            var wait = new WaitForSeconds(1f);
            while (true)
            {
                string text = Read(system);
                if (text == null)
                {
                    // Cesium's list could not be read: go back to showing its own overlay on the strip.
                    Debug.LogWarning("[CF-Credits] credit list not readable, showing Cesium's overlay instead");
                    _fallback = true;
                    line.gameObject.SetActive(false);
                    ShowOnStrip(_rt);
                    var layout = GetComponentInParent<PanelLayout>();
                    if (layout != null) layout.Apply();
                    yield break;
                }
                if (line.text != text) line.text = text;
                yield return wait;
            }
        }

        static readonly PropertyInfo OnScreen =
            typeof(CesiumCreditSystem).GetProperty("onScreenCredits", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>"Google Maps", then every credit Cesium is showing for the tiles on the disc. Null if they cannot be read.</summary>
        static string Read(CesiumCreditSystem system)
        {
            try
            {
                if (system == null || OnScreen == null) return null;
                if (!(OnScreen.GetValue(system) is IEnumerable credits)) return null;
                var sb = new StringBuilder("<b>Google Maps</b>");
                bool first = true;
                foreach (object credit in credits)
                {
                    if (credit == null) continue;
                    if (!(credit.GetType().GetProperty("components")?.GetValue(credit) is IEnumerable parts)) continue;
                    string one = "";
                    foreach (object part in parts)
                    {
                        string t = part?.GetType().GetProperty("text")?.GetValue(part) as string;
                        if (!string.IsNullOrWhiteSpace(t)) one += (one.Length > 0 ? " " : "") + t.Trim();
                    }
                    if (one.Length == 0) continue;
                    sb.Append(first ? "      " : "  \u2022  ").Append("<noparse>").Append(one).Append("</noparse>");
                    first = false;
                }
                return sb.ToString();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[CF-Credits] " + e.Message);
                return null;
            }
        }

        void LateUpdate()
        {
            if (line == null || strip == null) return;
            bool show = Direct && Ready && strip.enabled;
            if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
            if (!show) return;
            // The strip is stretched to the footer's shape; the words keep their own proportions and fill it.
            Vector3 s = strip.transform.localScale;
            if (s.x <= 0f || s.y <= 0f || lineUnit <= 0f) return;
            line.transform.localScale = new Vector3(lineUnit / s.x, lineUnit / s.y, 1f);
            var box = new Vector2(s.x * 1.02f / lineUnit, s.y * 1.18f / lineUnit);
            if ((line.rectTransform.sizeDelta - box).sqrMagnitude > 0.01f) line.rectTransform.sizeDelta = box;
        }

        void OnDestroy()
        {
            if (_settings != null) Destroy(_settings);
            if (_rt != null) _rt.Release();
            if (_clear != null) Destroy(_clear);
        }
    }
}
