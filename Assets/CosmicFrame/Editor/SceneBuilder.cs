using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.XR.Hands;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CosmicFrame.EditorTools
{
    /// <summary>
    /// Builds (or rebuilds) the CosmicFrame objects in the open scene: the table stage, the map root,
    /// the sky dome and its materials. Safe to run again; it replaces what it made before.
    /// Menu: CosmicFrame > Build Scene.
    /// </summary>
    public static class SceneBuilder
    {
        const string Root = "Assets/CosmicFrame";
        const string MatDir = Root + "/Materials";
        /// <summary>Scene object that holds the two tracked hands and the panel pointers (PICO rig).</summary>
        public const string HandsObject = "XR Hands";

        static readonly Color SunGold = new Color(1.00f, 0.74f, 0.29f, 1f);
        static readonly Color MoonSilver = new Color(0.80f, 0.86f, 0.96f, 1f);
        static readonly Color Cyan = new Color(0.34f, 0.87f, 0.92f, 1f);
        static readonly Color Navy = new Color(0.043f, 0.075f, 0.149f, 1f);

        [MenuItem("CosmicFrame/Build Scene")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            if (!Directory.Exists(MatDir)) Directory.CreateDirectory(MatDir);
            ImportSettings();
            AssetDatabase.Refresh();

            var old = GameObject.Find("CosmicFrame");
            if (old != null) Object.DestroyImmediate(old);

            // ---- materials
            var unlit = Shader.Find("CosmicFrame/UnlitTint");
            var moonShader = Shader.Find("CosmicFrame/MoonDisc");
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (unlit == null || moonShader == null || lit == null) return "shaders not ready (unlit/moon/lit missing)";

            var sunPathMat = Mat("SunPath", unlit, SunGold);
            var moonPathMat = Mat("MoonPath", unlit, MoonSilver);
            var rimMat = Mat("Rim", unlit, new Color(Cyan.r, Cyan.g, Cyan.b, 0.9f));
            var sunDiscMat = Mat("SunDisc", unlit, new Color(1f, 0.93f, 0.78f, 1f), Tex("sky/sun-disc.png"));
            var moonDiscMat = Mat("MoonDisc", moonShader, Color.white, Tex("sky/moon-albedo.png"));
            var discMat = Mat("DiscBase", lit, Navy);
            discMat.SetColor("_BaseColor", new Color(0.09f, 0.12f, 0.18f, 1f));
            discMat.SetFloat("_Smoothness", 0.15f);
            var clayMat = Mat("TestSiteClay", lit, Color.white);
            clayMat.SetColor("_BaseColor", new Color(0.86f, 0.84f, 0.80f, 1f));
            clayMat.SetFloat("_Smoothness", 0.1f);
            var groundMat = Mat("TestSiteGround", lit, Color.white);
            groundMat.SetColor("_BaseColor", new Color(0.55f, 0.58f, 0.56f, 1f));
            groundMat.SetFloat("_Smoothness", 0.05f);

            EnsureRig(Mat("PointerRay", unlit, new Color(Cyan.r, Cyan.g, Cyan.b, 0.8f)));

            // ---- hierarchy
            var root = new GameObject("CosmicFrame");
            var plan = root.AddComponent<PlanState>();
            root.AddComponent<PicoPassthrough>();

            var stageGo = Child(root.transform, "Stage");
            var stage = stageGo.AddComponent<TabletopStage>();
            stageGo.transform.position = new Vector3(0f, 0.75f, 0.65f);
            float R = stage.discRadius;

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "DiscBase";
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(stageGo.transform, false);
            disc.transform.localScale = new Vector3(R * 2f, 0.004f, R * 2f);
            disc.transform.localPosition = new Vector3(0f, -0.0042f, 0f);
            disc.GetComponent<MeshRenderer>().sharedMaterial = discMat;
            disc.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            var rim = Line(stageGo.transform, "Rim", rimMat, 0.003f, Color.white, true);
            const int seg = 128;
            rim.positionCount = seg;
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                rim.SetPosition(i, new Vector3(Mathf.Sin(a) * R, 0.0005f, Mathf.Cos(a) * R));
            }

            // Compass letters lie just outside the rim. North is +Z.
            Label(stageGo.transform, "N", new Vector3(0f, 0.012f, R + 0.035f), 0.26f, SunGold);
            Label(stageGo.transform, "E", new Vector3(R + 0.035f, 0.012f, 0f), 0.2f, MoonSilver);
            Label(stageGo.transform, "S", new Vector3(0f, 0.012f, -R - 0.035f), 0.2f, MoonSilver);
            Label(stageGo.transform, "W", new Vector3(-R - 0.035f, 0.012f, 0f), 0.2f, MoonSilver);

            var mapGo = Child(stageGo.transform, "MapRoot");
            var map = mapGo.AddComponent<MapRoot>();
            map.plan = plan;
            map.stage = stage;
            BuildTestSite(mapGo.transform, clayMat, groundMat, plan.radiusM);
            map.Apply();

            var domeGo = Child(stageGo.transform, "SkyDome");
            var dome = domeGo.AddComponent<SkyDome>();
            dome.plan = plan;
            dome.sunPathTemplate = Line(domeGo.transform, "SunPath Template", sunPathMat, 0.0045f, Color.white, false);
            dome.moonPathTemplate = Line(domeGo.transform, "MoonPath Template", moonPathMat, 0.003f, Color.white, false);
            dome.sunMarker = Quad(domeGo.transform, "Sun", sunDiscMat, 0.07f).transform;
            var moonQuad = Quad(domeGo.transform, "Moon", moonDiscMat, 0.04f);
            dome.moonMarker = moonQuad.transform;
            dome.moonRenderer = moonQuad.GetComponent<Renderer>();
            dome.hourLabelTemplate = Label(domeGo.transform, "00", Vector3.zero, 0.16f, SunGold);
            dome.hourLabelTemplate.name = "Hour Template";

            var lightGo = GameObject.Find("Directional Light");
            if (lightGo != null)
            {
                var l = lightGo.GetComponent<Light>();
                l.shadows = LightShadows.Soft;
                l.shadowStrength = 0.85f;
                dome.sunLight = l;
            }

            ConfigureShadows();

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return "CosmicFrame scene objects built" + (lightGo == null ? " (no Directional Light found)" : "") + ". " + AppBuilder.Build();
        }

        // ------------------------------------------------------------ PICO rig

        /// <summary>
        /// Hands and panel input for PICO (the Quest version used Meta's camera rig, hands and canvas
        /// interactions). The XR Origin and PXR_Manager come from the PICOXR project template; this adds the
        /// two XR Hands hands, a pointer per fingertip and controller, and an EventSystem with XRUIInputModule.
        /// </summary>
        public static void EnsureRig(Material rayMat)
        {
            var old = GameObject.Find(HandsObject);
            if (old != null) Object.DestroyImmediate(old);
            var hands = new GameObject(HandsObject);
            var left = hands.AddComponent<Hand>();
            left.handedness = Handedness.Left;
            var right = hands.AddComponent<Hand>();
            right.handedness = Handedness.Right;
            Pointer(hands.transform, "Left Fingertip", SpatialUiPointer.Source.LeftFingertip, left, null);
            Pointer(hands.transform, "Right Fingertip", SpatialUiPointer.Source.RightFingertip, right, null);
            Pointer(hands.transform, "Left Controller", SpatialUiPointer.Source.LeftController, null, rayMat);
            Pointer(hands.transform, "Right Controller", SpatialUiPointer.Source.RightController, null, rayMat);

            var es = Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include);
            if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();
            // Only one input module may drive the EventSystem: XR Interaction Toolkit's, which also takes the mouse.
            foreach (var m in es.GetComponents<BaseInputModule>())
                if (!(m is XRUIInputModule)) Object.DestroyImmediate(m);
            var module = es.GetComponent<XRUIInputModule>();
            if (module == null) module = es.gameObject.AddComponent<XRUIInputModule>();
            module.enableMouseInput = true;
        }

        static void Pointer(Transform parent, string name, SpatialUiPointer.Source source, Hand hand, Material rayMat)
        {
            var go = Child(parent, name);
            var p = go.AddComponent<SpatialUiPointer>();
            p.source = source;
            p.hand = hand;
            if (rayMat == null) return;
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = rayMat;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.widthMultiplier = 0.002f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            p.rayLine = line;
        }

        // ------------------------------------------------------------ helpers

        static GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        static Texture2D Tex(string rel) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Art/" + rel);

        static Material Mat(string name, Shader shader, Color color, Texture tex = null)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Tint")) m.SetColor("_Tint", color);
            if (tex != null && m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static LineRenderer Line(Transform parent, string name, Material mat, float width, Color color, bool loop)
        {
            var go = Child(parent, name);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = mat;
            l.useWorldSpace = false;
            l.loop = loop;
            l.widthMultiplier = width;
            l.startColor = l.endColor = color;
            l.numCapVertices = 4;
            l.numCornerVertices = 2;
            l.shadowCastingMode = ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.alignment = LineAlignment.View;
            return l;
        }

        static GameObject Quad(Transform parent, string name, Material mat, float size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localScale = Vector3.one * size;
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return q;
        }

        static TextMeshPro Label(Transform parent, string text, Vector3 localPos, float fontSize, Color color)
        {
            var go = Child(parent, "Label " + text);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<TextMeshPro>();
            t.text = text;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(0.12f, 0.05f);
            go.AddComponent<FaceViewer>();
            return t;
        }

        // A stand-in town (metres) so the sky, light and alignment can be tested before the real 3D map is connected.
        static void BuildTestSite(Transform mapRoot, Material clay, Material ground, float radiusM)
        {
            var site = Child(mapRoot, "TestSite (placeholder until Cesium is connected)");

            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = "Ground";
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(site.transform, false);
            g.transform.localScale = new Vector3(radiusM * 2f, 0.5f, radiusM * 2f);
            g.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            var gr = g.GetComponent<MeshRenderer>();
            gr.sharedMaterial = ground;
            gr.shadowCastingMode = ShadowCastingMode.Off;

            // Landmark at the centre: a clock tower with a spire, 80 m to the tip.
            Box(site.transform, "Tower", clay, new Vector3(0, 27.5f, 0), new Vector3(14, 55, 14));
            var spire = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spire.name = "Spire";
            spire.transform.SetParent(site.transform, false);
            spire.transform.localScale = new Vector3(5f, 12.5f, 5f);
            spire.transform.localPosition = new Vector3(0f, 67.5f, 0f);
            spire.GetComponent<MeshRenderer>().sharedMaterial = clay;
            var dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dome.name = "Dome";
            dome.transform.SetParent(site.transform, false);
            dome.transform.localScale = new Vector3(60, 44, 60);
            dome.transform.localPosition = new Vector3(120, 18, 60);
            dome.GetComponent<MeshRenderer>().sharedMaterial = clay;
            Box(site.transform, "Hall", clay, new Vector3(120, 9, 60), new Vector3(90, 18, 70));

            var rng = new System.Random(7);
            for (int i = 0; i < 90; i++)
            {
                double ang = rng.NextDouble() * System.Math.PI * 2.0;
                double dist = 110 + rng.NextDouble() * (radiusM - 160);
                float x = (float)(System.Math.Sin(ang) * dist), z = (float)(System.Math.Cos(ang) * dist);
                if (Mathf.Abs(x - 120) < 80 && Mathf.Abs(z - 60) < 70) continue;
                float w = 24 + (float)rng.NextDouble() * 46, d = 24 + (float)rng.NextDouble() * 46;
                float h = 9 + (float)rng.NextDouble() * 26;
                var b = Box(site.transform, "Block " + i, clay, new Vector3(x, h * 0.5f, z), new Vector3(w, h, d));
                b.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 90f, 0f);
            }
        }

        static GameObject Box(Transform parent, string name, Material mat, Vector3 pos, Vector3 size)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.localPosition = pos;
            b.transform.localScale = size;
            b.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return b;
        }

        static void ImportSettings()
        {
            if (!Directory.Exists(Root + "/Art")) return;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Art" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) continue;
                bool sky = path.Contains("/sky/");
                var type = sky ? TextureImporterType.Default : TextureImporterType.Sprite;
                if (imp.textureType == type && imp.alphaIsTransparency && imp.wrapMode == TextureWrapMode.Clamp) continue;
                imp.textureType = type;
                imp.alphaIsTransparency = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.mipmapEnabled = true;
                imp.SaveAndReimport();
            }
        }

        // The model is centimetres tall, so shadows only need to cover the table, at high resolution.
        static void ConfigureShadows()
        {
            // Only the project's own URP assets; the package's default asset is read-only.
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(guid));
                var so = new SerializedObject(asset);
                Set(so, "m_ShadowDistance", 4f);
                SetInt(so, "m_MainLightShadowmapResolution", 2048);
                SetInt(so, "m_ShadowCascadeCount", 1);
                SetInt(so, "m_MainLightShadowsSupported", 1);
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(asset);
            }
        }

        static void Set(SerializedObject so, string name, float v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.floatValue = v;
        }

        static void SetInt(SerializedObject so, string name, int v)
        {
            var p = so.FindProperty(name);
            if (p == null) return;
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v != 0;
            else p.intValue = v;
        }
    }
}
