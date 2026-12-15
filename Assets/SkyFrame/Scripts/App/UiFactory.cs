using System;
using SkyFrame.Interaction;
using UnityEngine;
using UnityEngine.UI;

namespace SkyFrame.App
{
    /// <summary>Builds world-space UI and simple materials from code, so the app needs no prefabs.</summary>
    public static class UiFactory
    {
        static Font _font;
        static Material _baseMaterial;

        /// <summary>Destroy that also works in the Editor outside play mode (used by the preview tools).</summary>
        public static void SafeDestroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        public static Font DefaultFont => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        /// <summary>A copy of the pipeline's default lit material, tinted and optionally glowing.</summary>
        public static Material MakeMaterial(Color color, float glow = 0f)
        {
            if (_baseMaterial == null)
            {
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _baseMaterial = probe.GetComponent<Renderer>().sharedMaterial;
                SafeDestroy(probe);
            }

            var m = new Material(_baseMaterial) { color = color };
            if (glow > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * glow);
            }
            return m;
        }

        public static GameObject Primitive(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, string name)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            SafeDestroy(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>A world-space canvas where one canvas unit is one millimetre.</summary>
        public static RectTransform Canvas(Transform parent, string name, Vector2 sizeMm)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = sizeMm;
            rt.localScale = Vector3.one * 0.001f;
            return rt;
        }

        public static Image Panel(RectTransform parent, Vector2 pos, Vector2 size, Color color, string name = "Panel")
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        public static Text Label(RectTransform parent, Vector2 pos, Vector2 size, string text, int fontSize,
            TextAnchor anchor = TextAnchor.UpperLeft, Color? color = null)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.GetComponent<Text>();
            t.font = DefaultFont;
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.color = color ?? Color.white;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.supportRichText = true;
            t.text = text;
            return t;
        }

        public static SpatialButton Button(RectTransform parent, Vector2 pos, Vector2 size, string text, Action onPressed)
        {
            var bg = Panel(parent, pos, size, Color.gray, "Button " + text);
            var label = Label((RectTransform)bg.transform, Vector2.zero, size, text, 14, TextAnchor.MiddleCenter);
            label.raycastTarget = false;

            // Collider is in canvas units (mm); depth gives fingertips room to register a poke.
            var box = bg.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(size.x, size.y, 16f);
            box.isTrigger = true;

            var button = bg.gameObject.AddComponent<SpatialButton>();
            button.Background = bg;
            button.OnPressed = onPressed;
            return button;
        }
    }
}
