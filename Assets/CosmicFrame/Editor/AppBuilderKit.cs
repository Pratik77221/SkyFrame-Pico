using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace CosmicFrame.EditorTools
{
    /// <summary>
    /// Builds the panels from the UI kit Codex designed (Art/v2): its sprites, icons, colour and type tokens,
    /// and its exact layouts (panel-layouts.json, millimetres from each panel's top-left). The layouts are
    /// followed as given; the panel scripts are then wired to the elements by their ids.
    /// </summary>
    public static partial class AppBuilder
    {
        const string KitDir = Root + "/Art/v2";
        static JObject _kitLayouts, _kitTokens;
        static JObject KitLayouts => _kitLayouts ??= JObject.Parse(File.ReadAllText(KitDir + "/panel-layouts.json"));
        static JObject KitTokens => _kitTokens ??= JObject.Parse(File.ReadAllText(KitDir + "/ui-tokens.json"));

        /// <summary>The kit drops the grab strip under each panel: panels are moved by grabbing them.</summary>
        const float KitGrabStripMm = 55f;

        static Color KitColour(string token)
        {
            var c = KitTokens["colours"][token];
            if (c == null) c = KitTokens["colours"]["text"];
            return Flat(Hex(((string)c).TrimStart('#')));
        }

        static Color KitState(string state, string part) => Flat(Hex(((string)KitTokens["states"][state][part]).TrimStart('#')));

        /// <summary>
        /// The kit's control fills and edges are faint see-through whites and golds, which Codex blended over the
        /// panel in sRGB. The app renders in linear colour, where the same blend comes out much lighter (and a
        /// chosen button turns light brown). So each is turned into the solid colour it gives over the panel.
        /// </summary>
        static Color Flat(Color c)
        {
            if (c.a >= 0.99f) return c;
            const float bg = 42f / 255f;   // the panel's mid tone, #2A2A2A
            return new Color(bg + (c.r - bg) * c.a, bg + (c.g - bg) * c.a, bg + (c.b - bg) * c.a, 1f);
        }
        static float KitSize(string style) => (float)(KitTokens["type"][style] ?? KitTokens["type"]["body"])["sizeMm"];
        static Sprite KitShape(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{KitDir}/shapes/{name}.png");
        static Sprite KitIcon(string name) => string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Sprite>($"{KitDir}/icons/{name}.png");

        /// <summary>Sprite import settings from the kit: 4 px per mm (PPU 400 against the canvases' 100), exact 9-slice borders.</summary>
        static void ImportKit()
        {
            _kitLayouts = null;
            _kitTokens = null;
            var sprites = (JObject)KitTokens["sprites"];
            var files = Directory.GetFiles(KitDir + "/shapes", "*.png").Concat(Directory.GetFiles(KitDir + "/icons", "*.png"));
            foreach (string raw in files)
            {
                string path = raw.Replace('\\', '/');
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                string name = Path.GetFileNameWithoutExtension(path);
                string key = name == "badge-stroke" ? "badge"
                    : name.EndsWith("-stroke-selected") ? name.Replace("-stroke-selected", "-normal")
                    : name.EndsWith("-stroke") ? name.Replace("-stroke", "-normal") : name;
                Vector4 border = Vector4.zero;
                if (path.Contains("/shapes/") && sprites[key] != null)
                {
                    var b = sprites[key]["borderPxLTRB"];
                    border = new Vector4((float)b[0], (float)b[3], (float)b[2], (float)b[1]);   // Unity: left, bottom, right, top
                }
                bool same = imp.textureType == TextureImporterType.Sprite && Mathf.Approximately(imp.spritePixelsPerUnit, 400f)
                    && imp.spriteBorder == border && imp.mipmapEnabled && imp.textureCompression == TextureImporterCompression.Uncompressed;
                if (same) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 400f;
                var settings = new TextureImporterSettings();
                imp.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                imp.SetTextureSettings(settings);
                // Mip maps: without them thin outlines and small icons shimmer when a panel is seen small or at a slant.
                imp.mipmapEnabled = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Trilinear;
                imp.anisoLevel = 4;
                imp.alphaIsTransparency = true;
                imp.sRGBTexture = true;
                imp.spriteBorder = border;
                imp.SaveAndReimport();
            }
        }

        /// <summary>One built panel: its canvas, background, and every element by its id in the layout.</summary>
        class Kit
        {
            public RectTransform root, background;
            public float width, bodyHeight;
            public readonly Dictionary<string, RectTransform> el = new Dictionary<string, RectTransform>();
            public readonly Dictionary<string, Button> btn = new Dictionary<string, Button>();
            public readonly Dictionary<string, TMP_Text> text = new Dictionary<string, TMP_Text>();
            public readonly Dictionary<string, GameObject> on = new Dictionary<string, GameObject>();
            public readonly Dictionary<string, Image> icon = new Dictionary<string, Image>();
            public readonly Dictionary<string, Image> onIcon = new Dictionary<string, Image>();
            public readonly Dictionary<string, RectTransform> fill = new Dictionary<string, RectTransform>();
            public readonly Dictionary<string, Image[]> dots = new Dictionary<string, Image[]>();
            public readonly Dictionary<string, JObject> spec = new Dictionary<string, JObject>();
            public RectTransform R(string id) => el.TryGetValue(id, out var r) ? r : null;
            public Button B(string id) => btn.TryGetValue(id, out var b) ? b : null;
            public TMP_Text T(string id) => text.TryGetValue(id, out var t) ? t : null;
            public GameObject On(string id) => on.TryGetValue(id, out var g) ? g : null;
        }

        static JObject KitLayout(string panel, string state)
        {
            if (panel == "map-controls") return MapControlsLayout();
            var layout = KitLayouts["panels"].Cast<JObject>().First(p => (string)p["id"] == panel && (string)p["state"] == state);
            if (KitBoxes.TryGetValue(panel, out var boxes)) layout = Rebox(layout, boxes);
            if (KitMoved.TryGetValue(panel, out var gone))
                foreach (var e in layout["elements"].Where(e => gone.Contains((string)e["id"])).ToList()) e.Remove();
            return layout;
        }

        /// <summary>Elements taken out of a panel because they now have a panel of their own.</summary>
        static readonly Dictionary<string, HashSet<string>> KitMoved = new Dictionary<string, HashSet<string>>
        {
            ["place"] = new HashSet<string> { "divider-409", "move-map", "radius-minus", "radius-caption", "radius-value", "radius-plus" },
        };

        /// <summary>
        /// Move map and Map radius on a small panel of their own under Place: the same controls Codex drew at the
        /// foot of the Place panel, lifted out with their spacing kept (410 x 85 mm).
        /// </summary>
        static JObject MapControlsLayout()
        {
            var place = KitLayouts["panels"].Cast<JObject>().First(p => (string)p["id"] == "place" && (string)p["state"] == "default");
            var ids = new[] { "move-map", "radius-minus", "radius-caption", "radius-value", "radius-plus" };
            const float lift = 460f;   // their row sat at 480 mm; here it sits 20 mm from the top
            var elements = new JArray();
            foreach (JObject e in place["elements"].Where(e => ids.Contains((string)e["id"])))
            {
                var c = (JObject)e.DeepClone();
                c["y"] = F(c, "y") - lift;
                if (c["textBoxMm"] is JObject tb) tb["y"] = F(tb, "y") - lift;
                if (c["iconBoxMm"] is JObject ib) ib["y"] = F(ib, "y") - lift;
                elements.Add(c);
            }
            return new JObject { ["id"] = "map-controls", ["state"] = "default", ["w"] = 410f, ["h"] = 85f, ["background"] = "panel", ["elements"] = elements };
        }

        /// <summary>
        /// Tighter boxes for panels that must stay slim. The timeline lies on the table in front of the map, as it
        /// always did, so it keeps Codex's controls and look but packs them into two rows (572 x 140 mm, not 650 x 180).
        /// Each entry is x, y, w, h in mm; "@size" is the panel's body size.
        /// </summary>
        static readonly Dictionary<string, Dictionary<string, float[]>> KitBoxes = new Dictionary<string, Dictionary<string, float[]>>
        {
            // Place without its old bottom row ends 20 mm under Centre on target.
            ["place"] = new Dictionary<string, float[]> { ["@size"] = new[] { 410f, 470f } },
            ["timeline"] = new Dictionary<string, float[]>
            {
                ["@size"] = new[] { 572f, 140f },
                ["clock"] = new[] { 16f, 16f, 110f, 42f },
                ["date"] = new[] { 136f, 14f, 220f, 45f },
                ["previous-day"] = new[] { 366f, 14f, 90f, 45f },
                ["next-day"] = new[] { 466f, 14f, 90f, 45f },
                ["previous-minute"] = new[] { 16f, 69f, 90f, 45f },
                ["time-slider"] = new[] { 116f, 69f, 340f, 45f },
                ["next-minute"] = new[] { 466f, 69f, 90f, 45f },
                ["slider-start"] = new[] { 116f, 116f, 80f, 16f },
                ["slider-end"] = new[] { 376f, 116f, 80f, 16f },
            },
        };

        /// <summary>A copy of a layout with its elements moved into new boxes; labels and icons keep their place inside.</summary>
        static JObject Rebox(JObject layout, Dictionary<string, float[]> boxes)
        {
            var copy = (JObject)layout.DeepClone();
            bool grab = copy["elements"].Any(e => (string)e["type"] == "grab");
            if (boxes.TryGetValue("@size", out var size))
            {
                copy["w"] = size[0];
                copy["h"] = size[1] + (grab ? KitGrabStripMm : 0f);
            }
            foreach (JObject e in copy["elements"])
            {
                if (!boxes.TryGetValue((string)e["id"], out var b)) continue;
                float ox = F(e, "x"), oy = F(e, "y"), ow = F(e, "w"), oh = F(e, "h");
                e["x"] = b[0]; e["y"] = b[1]; e["w"] = b[2]; e["h"] = b[3];
                if (e["textBoxMm"] is JObject tb)
                {
                    float sy = b[3] / oh;
                    tb["x"] = b[0] + (F(tb, "x") - ox);
                    tb["y"] = b[1] + (F(tb, "y") - oy) * sy;
                    tb["w"] = F(tb, "w") + (b[2] - ow);
                    tb["h"] = F(tb, "h") * sy;
                }
                if (e["iconBoxMm"] is JObject ib)
                {
                    ib["x"] = b[0] + (F(ib, "x") - ox);
                    ib["y"] = b[1] + (b[3] - F(ib, "h")) * 0.5f;
                }
            }
            return copy;
        }

        /// <summary>
        /// A panel from the kit. The base state's elements are built where the layout puts them; elements that
        /// only other states use are built too, switched off, for the panel's script to show.
        /// </summary>
        static Kit KitPanel(Transform parent, string name, string panelId, string baseState, params string[] otherStates)
        {
            var states = new List<string> { baseState };
            states.AddRange(otherStates);
            var layouts = states.Select(s => KitLayout(panelId, s)).ToList();
            JObject main = layouts[0];
            bool grabStrip = main["elements"].Any(e => (string)e["type"] == "grab");
            float w = (float)main["w"];
            float Body(JObject l) => (float)l["h"] - (l["elements"].Any(e => (string)e["type"] == "grab") ? KitGrabStripMm : 0f);
            float bodyH = Body(main);
            float rootH = layouts.Max(Body);

            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<GraphicRaycaster>();
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(w, rootH);
            rt.localScale = Vector3.one * 0.0007f;

            var kit = new Kit { root = rt, width = w, bodyHeight = bodyH };
            string bgName = (string)main["background"];
            if (!string.IsNullOrEmpty(bgName))
            {
                var bg = Img(rt, "Background", KitShape(bgName), Color.white, 0, 0, w, bodyH, true, 1f);
                bg.raycastTarget = true;   // the panel is grabbed by its surface
                kit.background = bg.rectTransform;
            }

            var seen = new HashSet<string>();
            for (int s = 0; s < layouts.Count; s++)
                foreach (JObject e in layouts[s]["elements"])
                {
                    string id = (string)e["id"];
                    if ((string)e["type"] == "grab" || !seen.Add(id)) continue;
                    var made = KitElement(kit, rt, e);
                    if (made == null) continue;
                    kit.el[id] = made;
                    kit.spec[id] = e;
                    if (s > 0) made.gameObject.SetActive(false);
                }
            return kit;
        }

        static TextAlignmentOptions KitAlign(string a, bool middle)
        {
            if (middle) return a == "left" ? TextAlignmentOptions.MidlineLeft : a == "right" ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.Midline;
            return a == "left" ? TextAlignmentOptions.TopLeft : a == "right" ? TextAlignmentOptions.TopRight : TextAlignmentOptions.Top;
        }

        static float F(JToken t, string k) => (float)t[k];

        static RectTransform KitElement(Kit kit, RectTransform parent, JObject e)
        {
            string id = (string)e["id"], type = (string)e["type"];
            float x = F(e, "x"), y = F(e, "y"), w = F(e, "w"), h = F(e, "h");
            string style = (string)e["style"] ?? "body";
            string colour = (string)e["colour"] ?? "text";
            string text = (string)e["text"] ?? "";
            switch (type)
            {
                case "text":
                {
                    var t = Txt(parent, id, text, KitSize(style), KitColour(colour), x, y, w, h, KitAlign((string)e["alignment"], false), FontStyles.Normal);
                    t.overflowMode = TextOverflowModes.Ellipsis;
                    t.lineSpacing = -6f;
                    kit.text[id] = t;
                    return t.rectTransform;
                }
                case "icon":
                {
                    var i = Img(parent, id, KitIcon((string)e["icon"]), KitColour(colour), x, y, w, h, false, 1f);
                    i.raycastTarget = false;
                    kit.icon[id] = i;
                    return i.rectTransform;
                }
                case "divider":
                {
                    var d = Img(parent, id, KitShape("divider"), KitColour("edge"), x, y, w, Mathf.Max(h, 1f), true, 1f);
                    d.raycastTarget = false;
                    return d.rectTransform;
                }
                case "badge":
                {
                    var b = Img(parent, id, KitShape("badge"), KitState("hover", "fill"), x, y, w, h, true, 1f);
                    b.raycastTarget = false;
                    var t = Txt(b.rectTransform, "Label", text, KitSize(style), KitColour(colour), 0, 0, w, h, TextAlignmentOptions.Midline, FontStyles.Normal);
                    kit.text[id] = t;
                    return b.rectTransform;
                }
                case "button": return KitButton(kit, parent, e);
                case "slider": return KitSlider(kit, parent, e);
                case "level":
                {
                    // Ten short segments (12 mm, 20 mm apart), lit in gold up to the level, and "6 / 10" after them.
                    var box = Rect(parent, id, x, y, w, h);
                    const int count = 10;
                    const float segW = 12f, pitch = 20f, segH = 8f;
                    float v = e["value"] != null ? (float)e["value"] : 0f;
                    var segs = new Image[count];
                    for (int i = 0; i < count; i++)
                    {
                        segs[i] = Img(box, "Segment " + (i + 1), KitShape("badge"), i < Mathf.RoundToInt(v * count) ? KitColour("gold") : KitState("pressed", "fill"),
                            i * pitch, (h - segH) * 0.5f, segW, segH, true, 1f);
                        segs[i].pixelsPerUnitMultiplier = 4f;   // small corners on small segments
                        segs[i].raycastTarget = false;
                    }
                    kit.dots[id] = segs;
                    var t = Txt(box, "Value", text, KitSize(style), KitColour("text"), 240f, 0, w - 240f, h, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                    kit.text[id] = t;
                    return box;
                }
                case "dots":
                {
                    var box = Rect(parent, id, x, y, w, h);
                    int total = e["total"] != null ? (int)e["total"] : 6, value = e["value"] != null ? (int)e["value"] : 1;
                    float pitch = w / total, size = Mathf.Min(h, pitch * 0.55f, 9f);
                    var list = new Image[total];
                    for (int i = 0; i < total; i++)
                    {
                        list[i] = Img(box, "Dot " + (i + 1), KitShape("round-normal"), i < value ? KitColour("gold") : KitState("pressed", "fill"),
                            i * pitch + (pitch - size) * 0.5f, (h - size) * 0.5f, size, size, false, 1f);
                        list[i].raycastTarget = false;
                    }
                    kit.dots[id] = list;
                    return box;
                }
                case "renderTexture":
                {
                    var frame = Img(parent, id, KitShape("badge"), Color.white, x, y, w, h, true, 1f);
                    frame.raycastTarget = false;
                    frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                    return frame.rectTransform;
                }
                case "overlay":
                {
                    var o = Img(parent, id, KitShape("badge"), Hex("141414F5"), x, y, w, h, true, 1f);
                    o.raycastTarget = false;
                    var icon = KitIcon((string)e["icon"] ?? "warning");
                    float isz = Mathf.Min(18f, h - 8f);
                    var ic = Img(o.rectTransform, "Icon", icon, KitColour("gold"), 12, (h - isz) * 0.5f, isz, isz, false, 1f);
                    ic.raycastTarget = false;
                    var t = Txt(o.rectTransform, "Label", text, KitSize(style), KitColour("gold"), 12 + isz + 8, 0, w - isz - 32, h, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                    t.overflowMode = TextOverflowModes.Ellipsis;
                    kit.text[id] = t;
                    return o.rectTransform;
                }
            }
            return null;
        }

        /// <summary>
        /// A control: tinted white fill (normal / hover / pressed / disabled from the state tokens), a thin edge,
        /// and a "Selected" layer (gold fill, gold edge, gold icon) for the panel script to switch on.
        /// </summary>
        static RectTransform KitButton(Kit kit, RectTransform parent, JObject e)
        {
            string id = (string)e["id"], shape = (string)e["shape"] ?? "pill", state = (string)e["state"] ?? "normal";
            float x = F(e, "x"), y = F(e, "y"), w = F(e, "w"), h = F(e, "h");
            var bg = Img(parent, id, KitShape(shape + "-normal"), Color.white, x, y, w, h, true, 1f);
            if (shape == "round") bg.type = w == h ? Image.Type.Simple : Image.Type.Sliced;
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            var c = ColorBlock.defaultColorBlock;
            c.normalColor = KitState("normal", "fill");
            c.highlightedColor = KitState("hover", "fill");
            c.pressedColor = KitState("pressed", "fill");
            c.selectedColor = KitState("normal", "fill");
            c.disabledColor = KitState("disabled", "fill");
            c.colorMultiplier = 1f;
            c.fadeDuration = 0.08f;
            button.colors = c;
            bg.color = Color.white;

            var edge = Img(bg.rectTransform, "Edge", KitShape(shape + "-stroke"), KitColour("edge"), 0, 0, w, h, shape != "round" || w != h, 1f);
            edge.raycastTarget = false;

            string iconName = (string)e["icon"];
            var ib = e["iconBoxMm"] as JObject;
            Image icon = null;
            if (!string.IsNullOrEmpty(iconName) && ib != null)
            {
                icon = Img(bg.rectTransform, "Icon", KitIcon(iconName), KitColour("text"), F(ib, "x") - x, F(ib, "y") - y, F(ib, "w"), F(ib, "h"), false, 1f);
                icon.raycastTarget = false;
                kit.icon[id] = icon;
            }

            // Chosen: gold fill and edge, gold icon over the white one; the label stays white.
            // One object (the gold fill) carries the edge and icon, so switching it shows or hides the whole chosen look.
            var sf = Img(bg.rectTransform, "Selected", KitShape(shape + "-normal"), KitState("selected", "fill"), 0, 0, w, h, shape != "round" || w != h, 1f);
            var sel = sf.rectTransform;
            sf.raycastTarget = false;
            var se = Img(sel, "Edge", KitShape(shape + "-stroke-selected"), KitColour("gold"), 0, 0, w, h, shape != "round" || w != h, 1f);
            se.raycastTarget = false;
            if (icon != null)
            {
                var gi = Img(sel, "Icon", icon.sprite, KitColour("gold"), F(ib, "x") - x, F(ib, "y") - y, F(ib, "w"), F(ib, "h"), false, 1f);
                gi.raycastTarget = false;
                kit.onIcon[id] = gi;
            }
            sel.gameObject.SetActive(state == "selected");
            kit.on[id] = sel.gameObject;

            string text = (string)e["text"] ?? "";
            var tb = e["textBoxMm"] as JObject;
            if (tb != null && F(tb, "w") > 0f)
            {
                var label = Txt(bg.rectTransform, "Label", text, KitSize((string)e["style"] ?? "body"), KitColour(state == "disabled" ? "muted" : "text"),
                    F(tb, "x") - x, F(tb, "y") - y, F(tb, "w"), F(tb, "h"), KitAlign((string)e["alignment"], true), FontStyles.Normal);
                label.overflowMode = TextOverflowModes.Ellipsis;
                label.lineSpacing = -6f;
                kit.text[id] = label;
            }
            kit.btn[id] = button;
            return bg.rectTransform;
        }

        /// <summary>The time slider: a wide invisible hit area, a thin track, gold fill and an 18 mm gold knob.</summary>
        static RectTransform KitSlider(Kit kit, RectTransform parent, JObject e)
        {
            string id = (string)e["id"];
            float x = F(e, "x"), y = F(e, "y"), w = F(e, "w"), h = F(e, "h");
            const float knob = 18f, th = 2f;
            var hit = Img(parent, id, null, new Color(0f, 0f, 0f, 0f), x, y, w, h, false, 1f);
            hit.raycastTarget = true;
            var track = Img(hit.rectTransform, "Track", KitShape("slider-track"), KitColour("edge"), knob * 0.5f, (h - th) * 0.5f, w - knob, th, true, 1f);
            track.raycastTarget = false;
            var fillArea = Rect(hit.rectTransform, "Fill Area", knob * 0.5f, (h - th) * 0.5f, w - knob, th);
            var fillGo = new GameObject("Fill", typeof(RectTransform));
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.SetParent(fillArea, false);
            fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;
            var fill = fillGo.AddComponent<Image>();
            fill.sprite = KitShape("slider-track");
            fill.type = Image.Type.Sliced;
            fill.color = KitColour("gold");
            fill.raycastTarget = false;
            var slide = Rect(hit.rectTransform, "Handle Slide Area", knob * 0.5f, (h - knob) * 0.5f, w - knob, knob);
            var handleGo = new GameObject("Handle", typeof(RectTransform));
            var handle = (RectTransform)handleGo.transform;
            handle.SetParent(slide, false);
            handle.sizeDelta = new Vector2(knob, 0f);
            var knobImg = handleGo.AddComponent<Image>();
            knobImg.sprite = KitShape("slider-knob");
            knobImg.color = KitColour("gold");
            knobImg.preserveAspect = true;
            knobImg.raycastTarget = false;
            var slider = hit.gameObject.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handle;
            slider.targetGraphic = knobImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.transition = Selectable.Transition.None;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = e["value"] != null ? (float)e["value"] : 0f;
            kit.fill[id] = track.rectTransform;
            return hit.rectTransform;
        }

        /// <summary>Puts kit elements into one switchable group with the same rectangle as the panel.</summary>
        static GameObject KitGroup(Kit kit, string name, IEnumerable<string> ids)
        {
            var g = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)g.transform;
            rt.SetParent(kit.root, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            foreach (string id in ids)
            {
                var e = kit.R(id);
                if (e == null) continue;
                e.SetParent(rt, false);
                e.gameObject.SetActive(true);
            }
            return g;
        }

        /// <summary>Two lines in one button (a title and a quieter line under it) in place of its single label.</summary>
        static void KitTwoLines(Kit kit, string id, out TMP_Text title, out TMP_Text sub)
        {
            var b = kit.R(id);
            var tb = (JObject)kit.spec[id]["textBoxMm"];
            float x = F(tb, "x") - F(kit.spec[id], "x"), y = F(tb, "y") - F(kit.spec[id], "y"), w = F(tb, "w"), h = F(tb, "h");
            if (kit.text.TryGetValue(id, out var old) && old != null) Object.DestroyImmediate(old.gameObject);
            title = Txt(b, "Title", "", KitSize("body"), KitColour("text"), x, y, w, h * 0.55f, TextAlignmentOptions.BottomLeft, FontStyles.Normal);
            sub = Txt(b, "Subtitle", "", KitSize("caption"), KitColour("muted"), x, y + h * 0.55f, w, h * 0.45f, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            title.overflowMode = sub.overflowMode = TextOverflowModes.Ellipsis;
        }

        // ================================================================== panels

        /// <summary>Place: search, landmarks and saved plans in two tabs, centre on target, move map and map radius.</summary>
        static void BuildPlaceKit(Transform panels, PlanState plan, AlignmentController alignment, TablePlacement placement)
        {
            var presets = new[]
            {
                Place("Eiffel Tower", "Eiffel Tower, Paris", 48.8584, 2.2945, "Europe/Paris", 1f),
                Place("Big Ben", "Big Ben, London", 51.5007, -0.1246, "Europe/London", 0f),
                Place("Empire State", "Empire State Building, New York", 40.7484, -73.9857, "America/New_York", -5f),
                Place("Golden Gate", "Golden Gate Bridge, San Francisco", 37.8199, -122.4783, "America/Los_Angeles", -8f),
                Place("Tokyo Tower", "Tokyo Tower, Tokyo", 35.6586, 139.7454, "Asia/Tokyo", 9f),
                Place("Sydney Opera", "Sydney Opera House, Sydney", -33.8568, 151.2153, "Australia/Sydney", 10f),
                Place("Burj Khalifa", "Burj Khalifa, Dubai", 25.1972, 55.2744, "Asia/Dubai", 4f),
                Place("Gateway of India", "Gateway of India, Mumbai", 18.9220, 72.8347, "Asia/Kolkata", 5.5f),
            };
            var k = KitPanel(panels, "Places", "place", "default", "search-results", "search-empty", "saved", "saved-deleted", "saved-empty");
            Object.DestroyImmediate(k.R("search-help").gameObject);   // the status line says it

            // Groups the scripts switch between.
            var landmarks = KitGroup(k, "Landmarks", Enumerable.Range(0, 8).Select(i => "landmark-" + i));
            var results = KitGroup(k, "Results", new[] { "search-status", "result-0", "result-1", "result-2", "search-attribution" });
            var browse = KitGroup(k, "Browse", new string[0]);
            foreach (var t in new[] { k.R("search"), k.R("search-clear"), landmarks.transform as RectTransform, results.transform as RectTransform })
                t.SetParent(browse.transform, false);
            var saved = KitGroup(k, "Saved", new[] { "plan-0", "delete-0", "plan-1", "delete-1", "plan-2", "delete-2", "deleted-status", "undo", "empty-saved" });
            results.SetActive(false);
            saved.SetActive(false);

            var picker = k.root.gameObject.AddComponent<PlacePicker>();
            picker.plan = plan;
            picker.alignment = alignment;
            picker.presets = presets;
            picker.buttons = new Button[presets.Length];
            picker.selectedMarks = new Graphic[presets.Length];
            for (int i = 0; i < presets.Length; i++)
            {
                picker.buttons[i] = k.B("landmark-" + i);
                picker.selectedMarks[i] = k.On("landmark-" + i).GetComponent<Graphic>();
                k.T("landmark-" + i).text = presets[i].label;
            }
            picker.centreOnTargetButton = k.B("centre");

            var search = k.root.gameObject.AddComponent<PlaceSearch>();
            search.plan = plan;
            search.alignment = alignment;
            search.tileset = Object.FindAnyObjectByType<CesiumForUnity.Cesium3DTileset>(FindObjectsInactive.Include);
            search.keys = MapKeysAsset();
            search.searchButton = k.B("search");
            search.queryLabel = k.T("search");
            search.clearButton = k.B("search-clear");
            search.presetsGroup = landmarks;
            search.resultsGroup = results;
            search.normalInk = KitColour("text");
            search.chosenInk = KitColour("gold");
            search.promptInk = KitColour("muted");
            search.statusLabel = k.T("search-status");
            search.attributionLabel = k.T("search-attribution");
            search.typingMark = k.On("search");
            search.resultButtons = new[] { k.B("result-0"), k.B("result-1"), k.B("result-2") };
            search.resultLabels = new[] { k.T("result-0"), k.T("result-1"), k.T("result-2") };
            foreach (var b in search.resultButtons) b.gameObject.SetActive(false);
            k.B("search-clear").gameObject.SetActive(false);

            var s = k.root.gameObject.AddComponent<SavedPlans>();
            s.alignment = alignment;
            s.browseGroup = browse;
            s.savedGroup = saved;
            s.openButton = k.B("saved-tab");
            s.backButton = k.B("places-tab");
            s.placesTabOn = k.On("places-tab");
            s.savedTabOn = k.On("saved-tab");
            const int rows = 3;
            s.rowButtons = new Button[rows];
            s.rowTitles = new TMP_Text[rows];
            s.rowSubtitles = new TMP_Text[rows];
            s.rowCurrent = new GameObject[rows];
            s.deleteButtons = new Button[rows];
            for (int i = 0; i < rows; i++)
            {
                s.rowButtons[i] = k.B("plan-" + i);
                KitTwoLines(k, "plan-" + i, out s.rowTitles[i], out s.rowSubtitles[i]);
                s.rowCurrent[i] = k.On("plan-" + i);
                s.deleteButtons[i] = k.B("delete-" + i);
            }
            s.emptyLabel = k.T("empty-saved");
            s.emptyLabel.text = "No saved plans yet.\nSave an alignment from the result card.";
            s.undoButton = k.B("undo");
            s.deletedLabel = k.T("deleted-status");
            // More than three plans: a page row under the list (only shown when there is a second page).
            var savedRt = (RectTransform)saved.transform;
            s.prevButton = PageButton(k, savedRt, "page-prev", "chevron-left", 20f);
            s.nextButton = PageButton(k, savedRt, "page-next", "chevron-right", 345f);
            s.pageLabel = Txt(savedRt, "Page", "", KitSize("body"), KitColour("muted"), 75f, 330f, 260f, 45f, TextAlignmentOptions.Midline, FontStyles.Normal);

            MakeInteractive(k.root.gameObject);

            // Move map and Map radius: their own small panel under Place.
            var m = KitPanel(panels, "Map Controls", "map-controls", "default");
            var r = m.root.gameObject.AddComponent<RadiusControl>();
            r.plan = plan;
            r.label = m.T("radius-value");
            r.smallerButton = m.B("radius-minus");
            r.largerButton = m.B("radius-plus");
            UnityEditor.Events.UnityEventTools.AddPersistentListener(m.B("move-map").onClick, placement.Toggle);
            MakeInteractive(m.root.gameObject);
        }

        /// <summary>A round 45 mm icon button in the kit's style, for the saved plans' page row.</summary>
        static Button PageButton(Kit k, RectTransform parent, string id, string icon, float x)
        {
            const float y = 330f, size = 45f, ib = 20f;
            var spec = new JObject
            {
                ["id"] = id, ["type"] = "button", ["x"] = x, ["y"] = y, ["w"] = size, ["h"] = size,
                ["icon"] = icon, ["shape"] = "round", ["state"] = "normal",
                ["iconBoxMm"] = new JObject { ["x"] = x + (size - ib) * 0.5f, ["y"] = y + (size - ib) * 0.5f, ["w"] = ib, ["h"] = ib },
            };
            KitButton(k, parent, spec);
            var b = k.B(id);
            b.gameObject.SetActive(false);
            return b;
        }

        /// <summary>Alignment: Sun/Moon, the time window, metrics, lens and target height, and the actions.</summary>
        static void BuildResultKit(Transform panels, PlanState plan, AlignmentController alignment)
        {
            var k = KitPanel(panels, "Result Card", "result", "sun", "no-target", "off-map");
            var c = k.root.gameObject.AddComponent<ResultCard>();
            c.plan = plan;
            c.alignment = alignment;
            c.amber = KitColour("gold"); c.secondary = KitColour("muted"); c.danger = Danger;
            c.clockIcon = KitIcon("clock"); c.warningIcon = KitIcon("warning"); c.pinchIcon = KitIcon("hand-pinch");
            c.pinIcon = KitIcon("pin"); c.checkIcon = KitIcon("check"); c.saveSprite = KitIcon("save");

            c.heading = k.T("heading");
            c.estimatedBadge = k.R("estimated").gameObject;
            c.windowText = k.T("start-time");
            c.windowSub = k.T("end-time");
            c.metricsRow = KitGroup(k, "Metrics", new[] { "metric-icon-distance", "metric-distance", "metric-label-distance",
                "metric-icon-elevation", "metric-elevation", "metric-label-elevation", "metric-icon-bearing", "metric-bearing", "metric-label-bearing",
                "lens-icon", "lens", "lens-caption" });
            c.distanceValue = k.T("metric-distance");
            c.altitudeValue = k.T("metric-elevation");
            c.bearingValue = k.T("metric-bearing");
            c.status = k.T("status");
            // A second text in the same place for the explanations that replace the numbers.
            // It takes the place of the numbers (under the divider at 205 mm), which hide meanwhile.
            var st = k.spec["status"];
            c.message = Txt(k.root, "Message", "", KitSize("body"), KitColour("muted"), F(st, "x"), 222f, F(st, "w"), 90f, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            c.message.textWrappingMode = TextWrappingModes.Normal;
            c.status.textWrappingMode = TextWrappingModes.Normal;
            c.lens = k.T("lens");
            c.lensSub = k.T("lens-caption");
            c.heightCaption = k.T("height-caption");
            c.heightValue = k.T("height");
            c.heightDown5 = k.B("height-0");
            c.heightDown1 = k.B("height-1");
            c.heightUp1 = k.B("height-2");
            c.heightUp5 = k.B("height-3");
            c.holdButton = k.B("hold");
            c.holdLabel = k.T("hold");
            c.holdIcon = k.icon["hold"];
            c.holdOn = k.On("hold");
            c.viewButton = k.B("view");
            c.viewLabel = k.T("view");
            c.saveButton = k.B("save");
            c.saveLabel = k.T("save");
            c.saveIcon = k.icon["save"];
            c.clearButton = k.B("clear-target");
            c.expandButton = k.B("expand-map");
            k.On("expand-map").SetActive(false);

            // Everything about a picked target, and the short "pick a target" card shown before.
            c.targetGroup = KitGroup(k, "Target", k.el.Keys.Where(id => id != "sun" && id != "moon" && id != "heading"
                && !id.StartsWith("pick-") && id != "expand-map"
                && k.el[id].parent != c.metricsRow.transform).ToArray());   // the numbers stay in their own group, which hides as one
            c.metricsRow.transform.SetParent(c.targetGroup.transform, false);
            var msg = k.root.Find("Message");
            if (msg != null) msg.SetParent(c.targetGroup.transform, false);
            k.T("pick-prompt").text = "Pinch a building\non the map";
            k.T("pick-help").text = "Bring thumb and index finger to a building\nand pinch it to calculate an alignment.";
            c.noTargetGroup = KitGroup(k, "No Target", new[] { "pick-icon", "pick-prompt", "pick-help" });
            c.noTargetGroup.SetActive(false);
            c.background = k.background;
            c.fullHeight = k.bodyHeight;
            c.noTargetHeight = KitLayout("result", "no-target")["h"].Value<float>() - KitGrabStripMm;
            c.expandedHeight = KitLayout("result", "off-map")["h"].Value<float>() - KitGrabStripMm;

            var b = k.root.gameObject.AddComponent<BodyToggle>();
            b.alignment = alignment;
            b.sunButton = k.B("sun"); b.moonButton = k.B("moon");
            b.sunSelected = k.On("sun"); b.moonSelected = k.On("moon");
            b.sunLabel = k.T("sun"); b.moonLabel = k.T("moon");
            b.sunSelected.SetActive(alignment.body == SkyBody.Sun);
            b.moonSelected.SetActive(alignment.body == SkyBody.Moon);
            MakeInteractive(k.root.gameObject);
        }

        /// <summary>Time: the clock, the date (opens the calendar), day and minute steps, and the slider.</summary>
        static TimelinePanel BuildTimelineKit(Transform panels, PlanState plan, AlignmentController alignment)
        {
            var k = KitPanel(panels, "Timeline", "timeline", "default");
            var t = k.root.gameObject.AddComponent<TimelinePanel>();
            t.plan = plan;
            t.alignment = alignment;
            t.timeText = k.T("clock");
            KitTwoLines(k, "date", out t.dateText, out t.utcText);
            t.dateText.alignment = TextAlignmentOptions.Bottom;
            t.utcText.alignment = TextAlignmentOptions.Top;
            // What the date button says until the script fills it, so the panel never looks empty in the editor.
            t.dateText.text = "Tue 24 Nov 2026";
            t.utcText.text = "UTC+1:00";
            t.prevDayButton = k.B("previous-day");
            t.nextDayButton = k.B("next-day");
            t.minusButton = k.B("previous-minute");
            t.plusButton = k.B("next-minute");
            t.slider = k.R("time-slider").GetComponent<Slider>();
            t.slider.minValue = 0f;
            t.slider.maxValue = 1439f;
            t.slider.value = plan.minuteOfDay;
            // The alignment window, marked on the track in gold.
            var track = k.fill["time-slider"];
            t.track = track;
            var badge = Img(track, "Window", KitShape("slider-track"), new Color(1f, 0.776f, 0.36f, 0.55f), 0, -4f, 14f, 10f, true, 1f);
            badge.raycastTarget = false;
            badge.rectTransform.anchorMin = badge.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            badge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            badge.rectTransform.anchoredPosition = Vector2.zero;
            t.windowBadge = badge.rectTransform;
            badge.gameObject.SetActive(false);
            MakeInteractive(k.root.gameObject);
            // It stands in front of the map, so the sun path and hour marks (drawn through the map) must not show through it.
            OnTop(k.root.gameObject);
            return t;
        }

        /// <summary>Calendar: takes the Place panel's spot while open.</summary>
        static void BuildCalendarKit(Transform panels, PlanState plan, TimelinePanel timeline)
        {
            var k = KitPanel(panels, "Calendar", "calendar", "six-week");
            var host = Child(panels, "Date Picker");
            var d = host.AddComponent<DatePicker>();
            d.plan = plan;
            d.openButton = k == null ? null : timeline.GetComponentsInChildren<Button>(true).First(b => b.name == "date");
            d.openMark = timeline.transform.Find("date/Selected").gameObject;
            d.window = k.root.gameObject;
            d.hideWhileOpen = new[] { panels.Find("Places").gameObject, panels.Find("Map Controls").gameObject };
            d.monthLabel = k.T("month");
            d.prevButton = k.B("prev-month");
            d.nextButton = k.B("next-month");
            d.doneButton = k.B("close");

            // 42 cells (six weeks, Monday first) on the kit's 55 mm grid; the kit's day buttons are the template.
            var day1 = k.spec["day-1"];
            var template = k.R("day-1");
            const int cells = 42;
            const float x0 = 25f, y0 = 153f, pitch = 55f, size = 45f;
            var grid = KitGroup(k, "Days", new string[0]);
            d.dayButtons = new Button[cells];
            d.dayLabels = new TMP_Text[cells];
            d.daySelected = new GameObject[cells];
            d.dayToday = new GameObject[cells];
            d.dayMoon = new Image[cells];
            d.fullMoonSprite = KitIcon("full-moon");
            d.newMoonSprite = KitIcon("new-moon");
            d.dayInk = KitColour("text");
            d.selectedInk = KitColour("text");
            d.fullMoonColor = KitColour("text");
            d.newMoonColor = KitColour("muted");
            for (int i = 0; i < cells; i++)
            {
                var spec = new JObject(day1);
                spec["id"] = "cell-" + i;
                spec["x"] = x0 + (i % 7) * pitch;
                spec["y"] = y0 + (i / 7) * pitch;
                spec["state"] = "normal";
                spec["textBoxMm"] = new JObject { ["x"] = F(spec, "x") + 6f, ["y"] = F(spec, "y") + 6f, ["w"] = size - 12f, ["h"] = 30f };
                var cell = KitButton(k, (RectTransform)grid.transform, spec);
                string cid = "cell-" + i;
                d.dayButtons[i] = k.B(cid);
                d.dayLabels[i] = k.T(cid);
                d.daySelected[i] = k.On(cid);
                var today = Img(cell, "Today", KitShape("divider"), KitColour("text"), 14f, size - 9f, size - 28f, 1.5f, true, 1f);
                today.raycastTarget = false;
                today.gameObject.SetActive(false);
                d.dayToday[i] = today.gameObject;
                var moon = Img(cell, "Moon", d.fullMoonSprite, KitColour("text"), (size - 7f) * 0.5f, size - 15f, 7f, 7f, false, 1f);
                moon.raycastTarget = false;
                moon.gameObject.SetActive(false);
                d.dayMoon[i] = moon;
            }
            foreach (var id in k.el.Keys.Where(id => id.StartsWith("day-")).ToList()) Object.DestroyImmediate(k.el[id].gameObject);
            k.root.gameObject.SetActive(false);
            MakeInteractive(k.root.gameObject);
        }

        /// <summary>The viewfinder window: opens above the result card, which stays where it is.</summary>
        static void BuildViewfinderKit(Transform panels, Viewfinder v, Material imageMat)
        {
            var k = KitPanel(panels, "Viewfinder", "viewfinder", "clear", "blocked");
            v.window = k.root.gameObject;
            v.caption = k.T("subtitle");
            v.closeButton = k.B("close");
            var frame = k.R("camera-picture");
            var pictureGo = new GameObject("Picture", typeof(RectTransform));
            var prt = (RectTransform)pictureGo.transform;
            prt.SetParent(frame, false);
            prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one;
            prt.offsetMin = prt.offsetMax = Vector2.zero;
            var picture = pictureGo.AddComponent<RawImage>();
            picture.color = Color.white;
            picture.material = imageMat;
            picture.raycastTarget = false;
            v.image = picture;
            v.warning = k.R("warning").gameObject;
            v.warningText = k.T("warning");
            v.warning.SetActive(false);
            // Said on the picture when there is nothing to show yet.
            var fr = k.spec["camera-picture"];
            var notice = Img(frame, "Notice", null, Hex("141414F5"), 0, 0, F(fr, "w"), F(fr, "h"), false, 1f);
            notice.raycastTarget = false;
            v.message = Txt(notice.rectTransform, "Text", "", KitSize("body"), KitColour("muted"), 24, 0, F(fr, "w") - 48, F(fr, "h"), TextAlignmentOptions.Midline, FontStyles.Normal);
            v.message.textWrappingMode = TextWrappingModes.Normal;
            v.messageGroup = notice.gameObject;
            notice.gameObject.SetActive(false);
            v.lensButtons = new Button[v.lensMm.Length];
            v.lensSelected = new GameObject[v.lensMm.Length];
            for (int i = 0; i < v.lensMm.Length; i++)
            {
                v.lensButtons[i] = k.B("lens-" + i);
                v.lensSelected[i] = k.On("lens-" + i);
                k.T("lens-" + i).text = Mathf.RoundToInt(v.lensMm[i]) + " mm";
                v.lensSelected[i].SetActive(i == v.lens);
            }
            k.root.gameObject.SetActive(false);
            MakeInteractive(k.root.gameObject);
        }

        /// <summary>The bar that shows what is being typed, above the headset keyboard.</summary>
        static void BuildTypingKit(Transform parent, Transform panels)
        {
            var search = panels.GetComponentInChildren<PlaceSearch>(true);
            if (search == null) return;
            var k = KitPanel(parent, "Typing Bar", "typing", "typing");
            search.typingText = k.T("typed-text");
            search.typingText.richText = true;
            foreach (var g in k.root.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;   // only to be read
            search.typingBar = k.root.gameObject;
            OnTop(k.root.gameObject);
            k.root.gameObject.SetActive(false);
        }

        /// <summary>The app menu (left-hand menu gesture): sound, music, the guide, the map, the panels.</summary>
        static HandMenu BuildMenuKit(PlanState plan, TablePlacement placement, Shader unlit)
        {
            var root = Child(plan.transform, "Menu");
            var menu = root.AddComponent<HandMenu>();
            menu.placement = placement;
            var k = KitPanel(root.transform, "Hand Menu", "menu", "default");
            menu.panel = k.root.gameObject;
            menu.closeButton = k.B("close");
            menu.sfxToggle = k.B("sound-toggle"); menu.sfxToggleLabel = k.T("sound-toggle"); menu.sfxOn = k.On("sound-toggle");
            menu.sfxDown = k.B("sound-minus"); menu.sfxUp = k.B("sound-plus");
            menu.sfxSegments = k.dots["sound-level"]; menu.sfxLevelLabel = k.T("sound-level");
            menu.musicToggle = k.B("music-toggle"); menu.musicToggleLabel = k.T("music-toggle"); menu.musicOn = k.On("music-toggle");
            menu.musicDown = k.B("music-minus"); menu.musicUp = k.B("music-plus");
            menu.musicSegments = k.dots["music-level"]; menu.musicLevelLabel = k.T("music-level");
            menu.segmentOn = KitColour("gold");
            menu.segmentOff = KitState("pressed", "fill");
            menu.tutorialButton = k.B("replay-guide");
            menu.moveButton = k.B("move-map");
            menu.resetPanelsButton = k.B("reset-panels");
            k.T("reset-panels").text = "Reset layout";
            k.T("version").text = "SkyFrame " + PlayerSettings.bundleVersion;
            MakeInteractive(k.root.gameObject);
            OnTop(k.root.gameObject);
            k.root.gameObject.SetActive(false);
            return menu;
        }

        /// <summary>
        /// The first-run guide: the card, the outline that wraps the exact control a step is about, the ring on the
        /// map's rim (resize), and the marker over a tall building (pick).
        /// </summary>
        static Walkthrough BuildGuideKit(Transform panels, PlanState plan, AlignmentController alignment, TabletopStage stage, SkyDome dome, HandMenu menu)
        {
            var go = Child(panels, "Walkthrough");
            var w = go.AddComponent<Walkthrough>();
            w.plan = plan; w.alignment = alignment; w.stage = stage; w.dome = dome; w.menu = menu;
            w.viewfinder = Object.FindAnyObjectByType<Viewfinder>(FindObjectsInactive.Include);
            w.scaler = Object.FindAnyObjectByType<DiscScaler>(FindObjectsInactive.Include);
            w.layout = panels.GetComponent<PanelLayout>();
            w.surface = Object.FindAnyObjectByType<MapSurface>(FindObjectsInactive.Include);
            w.map = Object.FindAnyObjectByType<MapRoot>(FindObjectsInactive.Include);
            w.store = Object.FindAnyObjectByType<PlanStore>(FindObjectsInactive.Include);
            w.calendar = Object.FindAnyObjectByType<DatePicker>(FindObjectsInactive.Include);

            var k = KitPanel(panels, "Coach Card", "guide", "step-1-normal");
            w.card = k.root.gameObject;
            w.icon = k.icon.TryGetValue("step-icon", out var ic) ? ic : null;
            w.counter = k.T("step-number");
            w.title = k.T("step-title");
            w.body = k.T("step-copy");
            w.body.textWrappingMode = TextWrappingModes.Normal;
            w.body.overflowMode = TextOverflowModes.Overflow;
            w.body.rectTransform.sizeDelta = new Vector2(w.body.rectTransform.sizeDelta.x, 58f);   // room for the last card's three lines

            // One dot per step that has something to do (the kit drew six; there are seven now).
            int steps = (int)Walkthrough.Step.Done;
            var dotBox = k.R("progress");
            foreach (var old in k.dots["progress"]) Object.DestroyImmediate(old.gameObject);
            dotBox.sizeDelta = new Vector2(steps * 16f, dotBox.sizeDelta.y);
            w.dots = new Image[steps - 1];
            for (int i = 0; i < w.dots.Length; i++)
            {
                w.dots[i] = Img(dotBox, "Dot " + (i + 1), KitShape("round-normal"), KitState("pressed", "fill"), i * 16f + 3.5f, (dotBox.sizeDelta.y - 9f) * 0.5f, 9f, 9f, false, 1f);
                w.dots[i].raycastTarget = false;
            }
            w.dotOn = KitColour("gold");
            w.dotOff = KitState("pressed", "fill");
            w.doneInk = KitColour("gold");
            w.skipButton = k.B("skip-guide");
            w.nextButton = k.B("next-step");
            w.nextLabel = k.T("next-step");
            // In step order: welcome, place, radius, resize, target, height, time, date, body, hold, save, view, move, menu, done.
            w.icons = new[]
            {
                KitIcon("play"), KitIcon("search"), KitIcon("globe"), KitIcon("expand"), KitIcon("target"), KitIcon("height"), KitIcon("clock"),
                KitIcon("calendar"), KitIcon("sun"), KitIcon("pin"), KitIcon("save"), KitIcon("camera"), KitIcon("move"), KitIcon("hand-pinch"), KitIcon("check")
            };
            w.doneIcon = KitIcon("check");
            MakeInteractive(k.root.gameObject);
            OnTop(k.root.gameObject);

            // The outline: a canvas with nothing but a rounded gold stroke, laid around the control in use.
            var hgo = new GameObject("Coach Highlight", typeof(RectTransform));
            hgo.transform.SetParent(panels, false);
            var canvas = hgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            hgo.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            var stroke = hgo.AddComponent<Image>();
            stroke.sprite = KitShape("segmented-stroke-selected");
            stroke.type = Image.Type.Sliced;
            stroke.pixelsPerUnitMultiplier = 0.4f;   // a bolder line than a chosen button's, so it reads as a pointer
            stroke.color = KitColour("gold");
            stroke.raycastTarget = false;
            w.highlight = (RectTransform)hgo.transform;
            w.highlight.localScale = Vector3.one * 0.0007f;
            w.highlightGraphic = stroke;
            OnTop(hgo);
            hgo.SetActive(false);

            // What each step outlines: the exact controls, not their panel.
            w.pointers = new Walkthrough.Pointer[steps + 1];
            for (int i = 0; i < w.pointers.Length; i++) w.pointers[i] = new Walkthrough.Pointer { rects = new RectTransform[0] };
            var places = panels.Find("Places");
            var placeRects = new List<RectTransform> { Deep(places, "search") };
            for (int i = 0; i < 8; i++) placeRects.Add(Deep(places, "landmark-" + i));
            w.pointers[(int)Walkthrough.Step.Place].rects = placeRects.Where(r => r != null).ToArray();
            var card = panels.Find("Result Card");
            var timelinePanel = panels.Find("Timeline");
            w.pointers[(int)Walkthrough.Step.Radius].rects = new[] { (RectTransform)panels.Find("Map Controls") };
            w.pointers[(int)Walkthrough.Step.Height].rects = new[] { Deep(card, "height-caption"), Deep(card, "height"), Deep(card, "height-0"), Deep(card, "height-1"), Deep(card, "height-2"), Deep(card, "height-3") };
            w.pointers[(int)Walkthrough.Step.Time].rects = new[] { Deep(timelinePanel, "time-slider") };
            w.pointers[(int)Walkthrough.Step.Date].rects = new[] { Deep(timelinePanel, "date") };
            w.pointers[(int)Walkthrough.Step.Body].rects = new[] { Deep(card, "sun"), Deep(card, "moon") };
            w.pointers[(int)Walkthrough.Step.Hold].rects = new[] { Deep(card, "hold") };
            w.pointers[(int)Walkthrough.Step.Save].rects = new[] { Deep(card, "save") };
            w.pointers[(int)Walkthrough.Step.View].rects = new[] { Deep(card, "view") };
            w.pointers[(int)Walkthrough.Step.Move].rects = new[] { (RectTransform)places, (RectTransform)panels.Find("Calendar") };
            w.pointers[(int)Walkthrough.Step.Menu].rects = new[] { Deep(places, "settings") };

            // Pointers on the map. The ring takes its gold from vertex colours; the marker from its material.
            var unlit = Shader.Find("CosmicFrame/UnlitTint");
            Color gold = KitColour("gold");
            w.pointerInk = gold;
            var lineMat = Overlay(Mat("CoachLine", unlit, Color.white));

            var ringGo = Child(go.transform, "Rim Ring");
            var ring = ringGo.AddComponent<LineRenderer>();
            ring.sharedMaterial = lineMat;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.006f;
            ring.numCornerVertices = 2;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            ring.startColor = ring.endColor = gold;
            const int n = 96;
            ring.positionCount = n;
            float rimR = stage.discRadius * 1.03f;
            for (int i = 0; i < n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                ring.SetPosition(i, new Vector3(Mathf.Cos(t) * rimR, 0.004f, Mathf.Sin(t) * rimR));
            }
            w.rimRing = ring;
            ringGo.SetActive(false);

            var spot = Child(go.transform, "Building Mark");
            Billboard(spot.transform, "Ring", Overlay(Mat("CoachSpot", unlit, gold, Tex("shapes/ring-thick.png"))), 0.034f, Vector3.zero);
            Billboard(spot.transform, "Dot", Overlay(Mat("CoachDot", unlit, gold, Tex("shapes/dot.png"))), 0.008f, Vector3.zero);
            w.spot = spot.transform;
            spot.SetActive(false);

            k.root.gameObject.SetActive(false);
            return w;
        }

        /// <summary>A named element anywhere under a panel (the builders move elements into groups).</summary>
        static RectTransform Deep(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<RectTransform>(true))
                if (t.name == name) return t;
            Debug.LogWarning("walkthrough: nothing called " + name + " under " + root.name);
            return null;
        }

        /// <summary>"Shoot from here" above the standing figure: the kit's callout card, drawn over the buildings.</summary>
        static void BuildCalloutKit(Transform stand, AlignmentController alignment)
        {
            var go = Child(stand, "Callout");
            go.transform.localPosition = new Vector3(0f, 0.11f, 0f);
            go.transform.localScale = Vector3.one * 1.4f;   // readable from the seat, as the card it replaces was
            go.AddComponent<FaceViewer>();
            var k = KitPanel(go.transform, "Card", "map-callout", "default");
            k.root.localScale = Vector3.one * 0.0009f;
            foreach (var g in k.root.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            if (k.icon.TryGetValue("standing-figure", out var fig)) fig.color = Cyan;
            var c = go.AddComponent<StandCallout>();
            c.alignment = alignment;
            c.label = k.T("callout-title");
            c.metrics = k.T("callout-metrics");
            c.normalInk = KitColour("text");
            c.warnInk = KitColour("gold");
            OnTop(k.root.gameObject);
        }
    }
}
