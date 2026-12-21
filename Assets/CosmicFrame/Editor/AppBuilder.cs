using System.Collections.Generic;
using CesiumForUnity;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CosmicFrame.EditorTools
{
    /// <summary>
    /// Adds the working parts on top of the stage made by <see cref="SceneBuilder"/>: the real 3D map
    /// (Cesium), target picking and the alignment beam, the floating panels, and the sounds.
    /// Safe to run again; it replaces what it made before. Menu: CosmicFrame > Build App Layer.
    /// </summary>
    public static partial class AppBuilder
    {
        const string Root = "Assets/CosmicFrame";
        const string MatDir = Root + "/Materials";

        // Google Photorealistic 3D Tiles on Cesium ion: the fallback while no Google Maps key is set (see MapKeys).
        const long GoogleTilesAssetId = 2275207;
        const string MapKeysPath = Root + "/Settings/MapKeys.asset";

        // Colours. Dark, warm, smoky panels with one warm gold accent for everything the user can choose or
        // press; cyan is kept for the markers on the map itself (standing spot, sight line, rings).
        // From the UI kit (Art/v2/ui-tokens.json): neutral graphite, never warm; gold is the only accent.
        static readonly Color PanelBg = Hex("171717F5");
        static readonly Color PanelBgDense = Hex("2B2B2BFF");
        static readonly Color ControlStroke = Hex("6B6B6BFF");
        static readonly Color QuietStroke = Hex("4A4A4AFF");
        static readonly Color SelectedFill = Hex("3E3626FF");
        static readonly Color PanelStroke = Hex("FFFFFF30");
        static readonly Color TextPrimary = Hex("F4F4F4FF");
        static readonly Color TextSecondary = Hex("BDBDBDFF");
        static readonly Color SunGold = Hex("FFC65CFF");
        static readonly Color MoonSilver = Hex("D9DEE6FF");
        static readonly Color Accent = Hex("FFC65CFF");
        static readonly Color Cyan = Hex("58DCE8FF");               // map markers only
        static readonly Color Amber = Hex("FFC65CFF");
        static readonly Color Danger = Hex("F38D8DFF");

        // Type sizes in millimetres of font size (cap height / 0.72), from the tokens' cap heights.
        const float FTitle = 18f, FHeading = 16f, FBody = 12f, FCaption = 11f, FBig = 24f, FPreset = 10.5f;
        // Controls are 48 mm tall on the wings and 56 mm on the timeline (about 33 mm on the table after scaling).
        const float Ctl = 48f, CtlBig = 56f;

        // Where a seated user's eyes are relative to the disc centre (x right, y up, z away), from the tokens.
        static readonly Vector3 ReferenceEye = new Vector3(0f, 0.55f, -0.85f);

        [MenuItem("CosmicFrame/Build App Layer")]
        public static void BuildMenu() => Debug.Log(Build());

        public static string Build()
        {
            var plan = Object.FindAnyObjectByType<PlanState>();
            var stage = Object.FindAnyObjectByType<TabletopStage>();
            var map = Object.FindAnyObjectByType<MapRoot>();
            var dome = Object.FindAnyObjectByType<SkyDome>();
            if (plan == null || stage == null || map == null || dome == null) return "stage not built yet: run CosmicFrame > Build Scene first";

            ImportBorders();
            ImportKit();
            var unlit = Shader.Find("CosmicFrame/UnlitTint");
            var mapShader = Shader.Find("CosmicFrame/MapTile");
            if (unlit == null || mapShader == null) return "shaders not ready";

            foreach (string n in new[] { "Georeference" }) Remove(map.transform, n);
            foreach (string n in new[] { "Alignment", "MapInteraction", "Map Credits", "Viewfinder" }) Remove(stage.transform, n);
            var creditsMat = Mat("MapCredits", unlit, Color.white);
            foreach (string n in new[] { "Panels", "Sfx", "Placement", "Map Scaling", "Plan Store", "Typing Bar", "Menu", "Music", "Debug Commands", "Render Tuning" }) Remove(plan.transform, n);

            string mapNote = BuildMap(plan, stage, map, dome, mapShader);
            var alignment = BuildAlignment(plan, stage, map, dome, unlit);
            BuildMapInteraction(stage, map, alignment, unlit);
            var panels = BuildPanels(plan, stage, alignment);
            BuildViewfinder(panels, plan, stage, map, alignment, dome, unlit);
            BuildCredits(panels, creditsMat);
            BuildSfx(plan, alignment);
            var placement = BuildPlacement(plan, stage, unlit);
            placement.spawnOnPlace = new[] { stage.gameObject, panels.gameObject };
            foreach (var touch in stage.GetComponentsInChildren<TouchPicker>(true)) touch.placement = placement;
            BuildPlaceKit(panels, plan, alignment, placement);
            BuildCalendarKit(panels, plan, panels.GetComponentInChildren<TimelinePanel>(true));
            BuildStore(panels, plan, alignment);
            var music = BuildMusic(plan, placement);
            var menu = BuildMenuKit(plan, placement, unlit);
            menu.layout = panels.GetComponent<PanelLayout>();
            // The menu opens in the Place panel's spot and takes its place, as the calendar does.
            menu.anchorPanel = Rt(panels, "Places");
            menu.hideWhileOpen = new[] { panels.Find("Places").gameObject, panels.Find("Map Controls").gameObject };
            menu.calendar = panels.GetComponentInChildren<DatePicker>(true);
            if (menu.calendar != null) menu.calendar.menu = menu;   // each closes the other: they share the Place panel's spot
            menu.walkthrough = BuildGuideKit(panels, plan, alignment, stage, dome, menu);
            // The gear on the Place panel opens the same menu as the left-hand menu gesture.
            var gear = panels.Find("Places/settings").GetComponent<Button>();
            UnityEditor.Events.UnityEventTools.AddPersistentListener(gear.onClick, menu.Open);
            Child(plan.transform, "Render Tuning").AddComponent<RenderTuning>().stage = stage;
            // The sun light casts the buildings' shadows on the map (MapTile.shader reads the shadow map), which is
            // what a sun planner is for: keep it on. Any other light casts none.
            var sun = dome != null ? dome.sunLight : null;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                light.shadows = light == sun ? LightShadows.Soft : LightShadows.None;
                if (light == sun) light.shadowStrength = 0.85f;
            }
            // Development test hook: see DebugCommands. Remove before a store release.
            var debug = Child(plan.transform, "Debug Commands").AddComponent<DebugCommands>();
            debug.placement = placement;
            debug.menu = menu;
            debug.walkthrough = menu.walkthrough;
            debug.music = music;
            WireLayout(panels, stage);
            BuildScaler(plan, stage);
            menu.walkthrough.scaler = Object.FindAnyObjectByType<DiscScaler>(FindObjectsInactive.Include);
            panels.GetComponent<PanelGrab>().scaler = menu.walkthrough.scaler;

            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return "app layer built. " + mapNote;
        }

        // ------------------------------------------------------------ map

        static string BuildMap(PlanState plan, TabletopStage stage, MapRoot map, SkyDome dome, Shader mapShader)
        {
            var mapMat = Mat("MapTile", mapShader, Color.white);

            var geoGo = Child(map.transform, "Georeference");
            var geo = geoGo.AddComponent<CesiumGeoreference>();
            geo.SetOriginLongitudeLatitudeHeight(plan.longitude, plan.latitude, plan.groundHeightM);

            var tilesGo = Child(geoGo.transform, "Google Photorealistic 3D Tiles");
            var server = CesiumIonServer.defaultServer;
            bool hasToken = server != null && !string.IsNullOrEmpty(server.defaultIonAccessToken);
            var keys = MapKeysAsset();
            bool direct = keys.HasGoogle;
            // Without a key or a project token the tileset can only fail, so it stays switched off until there is one.
            tilesGo.SetActive(direct || hasToken);

            var tileset = tilesGo.AddComponent<Cesium3DTileset>();
            tileset.ionAssetID = GoogleTilesAssetId;
            // With a Google Maps key the tiles come from Google directly. The address (which carries the key) is
            // filled in by MapSource when the app runs, so the key is never saved into the scene.
            tileset.tilesetSource = direct ? CesiumDataSource.FromUrl : CesiumDataSource.FromCesiumIon;
            var source = tilesGo.AddComponent<MapSource>();
            source.keys = keys;
            source.tileset = tileset;
            tileset.opaqueMaterial = mapMat;
            tileset.createPhysicsMeshes = true;      // needed to point at buildings
            tileset.showCreditsOnScreen = true;      // attribution must stay visible
            tileset.maximumScreenSpaceError = 3f;      // MapTiles sets the play-time value per platform
            // The whole disc is always in view, so keep every tile on it loaded instead of dropping those off-screen.
            tileset.enableFrustumCulling = false;
            tileset.enableFogCulling = false;
            tileset.maximumCachedBytes = 256L * 1024 * 1024;
            tileset.maximumSimultaneousTileLoads = 12;
            tileset.preloadSiblings = false;         // the map does not pan: nothing beside the visible tiles is needed
            tilesGo.AddComponent<DiscTileExcluder>().plan = plan;
            // The map has a layer of its own, so the viewfinder's camera can see the map and nothing else.
            // Tiles take the layer of their tileset.
            int mapLayer = MapLayer();
            tilesGo.layer = mapLayer;

            var tiles = geoGo.AddComponent<MapTiles>();
            tiles.plan = plan;
            tiles.stage = stage;
            tiles.dome = dome;
            tiles.georeference = geo;
            tiles.tileset = tileset;

            // Shown while a newly chosen place is loading; the map itself stays hidden until it can stand at the right level.
            Remove(stage.transform, "Loading Label");
            var loading = WorldText(stage.transform, "Loading Label", "Loading map…", 0.22f, TextSecondary, new Vector2(0.5f, 0.08f));
            loading.transform.localPosition = new Vector3(0f, 0.10f, 0f);
            loading.gameObject.AddComponent<FaceViewer>();
            loading.gameObject.SetActive(false);
            tiles.loadingLabel = loading.gameObject;
            foreach (Transform c in map.transform)
                if (c.name.StartsWith("TestSite"))
                {
                    tiles.placeholder = c.gameObject;
                    foreach (Transform t in c.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = mapLayer;
                }

            return direct ? "Map: Google 3D Tiles, direct from Google (Map Tiles API key)."
                : hasToken ? "Map: Google 3D Tiles through Cesium ion (no Google Maps key in MapKeys yet)."
                : "Map: no Google Maps key and no Cesium ion token yet, tileset left switched off.";
        }

        /// <summary>The asset the owner pastes the Google Maps key into. Made once, never overwritten.</summary>
        static MapKeys MapKeysAsset()
        {
            var keys = AssetDatabase.LoadAssetAtPath<MapKeys>(MapKeysPath);
            if (keys != null) return keys;
            if (!AssetDatabase.IsValidFolder(Root + "/Settings")) AssetDatabase.CreateFolder(Root, "Settings");
            keys = ScriptableObject.CreateInstance<MapKeys>();
            AssetDatabase.CreateAsset(keys, MapKeysPath);
            AssetDatabase.SaveAssets();
            return keys;
        }

        [MenuItem("CosmicFrame/Open Map Keys")]
        static void OpenMapKeys()
        {
            var keys = MapKeysAsset();
            Selection.activeObject = keys;
            EditorGUIUtility.PingObject(keys);
        }

        // ------------------------------------------------------------ alignment visuals

        static AlignmentController BuildAlignment(PlanState plan, TabletopStage stage, MapRoot map, SkyDome dome, Shader unlit)
        {
            var beamMat = Overlay(Mat("AlignBeam", unlit, new Color(Cyan.r, Cyan.g, Cyan.b, 0.95f)));
            var ringMat = Overlay(Mat("AlignRing", unlit, Cyan, Tex("shapes/ring-thick.png")));
            var personMat = Overlay(Mat("AlignPerson", unlit, Cyan, Tex("icons/person.png")));
            var dotMat = Overlay(Mat("AlignDot", unlit, Color.white, Tex("shapes/dot.png")));

            var go = Child(stage.transform, "Alignment");
            var a = go.AddComponent<AlignmentController>();
            a.plan = plan; a.map = map; a.stage = stage; a.dome = dome;

            var beamGo = Child(go.transform, "Beam");
            var beam = beamGo.AddComponent<LineRenderer>();
            beam.sharedMaterial = beamMat;
            beam.useWorldSpace = false;
            beam.widthMultiplier = 0.0022f;
            beam.startColor = beam.endColor = Color.white;
            beam.numCapVertices = 4;
            beam.shadowCastingMode = ShadowCastingMode.Off;
            beam.receiveShadows = false;
            beam.alignment = LineAlignment.View;
            a.beam = beam;

            var target = Child(go.transform, "Target Marker");
            Billboard(target.transform, "Ring", ringMat, 0.018f, Vector3.zero);
            Billboard(target.transform, "Dot", dotMat, 0.005f, Vector3.zero);
            a.targetMarker = target.transform;

            // The figure stands on the street, so buildings can be in front of it. It is drawn twice: solid where
            // it is in view, and faintly through whatever hides it. Drawn on top of everything it would look as
            // if it floated in front of the buildings.
            const float ghost = 0.3f;
            Color faint = new Color(Cyan.r, Cyan.g, Cyan.b, ghost);
            var personGhost = Overlay(Mat("AlignPersonGhost", unlit, faint, Tex("icons/person.png")));
            var ringGhost = Overlay(Mat("AlignRingGhost", unlit, faint, Tex("shapes/ring-thick.png")));
            var personSolid = InScene(Mat("AlignPersonSolid", unlit, Cyan, Tex("icons/person.png")));
            var ringSolid = InScene(Mat("AlignRingSolid", unlit, Cyan, Tex("shapes/ring-thick.png")));
            var stand = Child(go.transform, "Stand Marker");
            var solid = new System.Collections.Generic.List<Renderer>();
            var through = new System.Collections.Generic.List<Renderer>();
            foreach (bool isGhost in new[] { true, false })
            {
                string tag = isGhost ? " Ghost" : "";
                var person = Billboard(stand.transform, "Person" + tag, isGhost ? personGhost : personSolid, 0.03f, new Vector3(0f, 0.018f, 0f));
                var foot = Quad(stand.transform, "Foot Ring" + tag, isGhost ? ringGhost : ringSolid, 0.016f);
                foot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                foot.transform.localPosition = new Vector3(0f, 0.0015f, 0f);   // clear of kerbs, cars and trees in the map
                (isGhost ? through : solid).Add(person.GetComponent<Renderer>());
                (isGhost ? through : solid).Add(foot.GetComponent<Renderer>());
            }
            a.standMarker = stand.transform;
            a.standSolid = solid.ToArray();
            a.standGhost = through.ToArray();
            a.standInk = Cyan;
            a.standWarnInk = Amber;
            a.ghostAlpha = ghost;
            // No label above the figure: the figure and its foot ring mark the spot, the result card has the numbers.

            // Full map detail right under the standing spot at all times, so its ground never shifts when the
            // viewfinder opens or closes.
            var probe = go.AddComponent<GroundProbe>();
            probe.alignment = a;
            probe.map = map;
            probe.tileset = Object.FindAnyObjectByType<Cesium3DTileset>(FindObjectsInactive.Include);

            var point = Child(go.transform, "Align Point");
            Billboard(point.transform, "Ring", ringMat, 0.024f, Vector3.zero);
            a.alignPoint = point.transform;

            target.SetActive(false);
            stand.SetActive(false);
            beamGo.SetActive(false);
            point.SetActive(false);
            return a;
        }

        static void BuildMapInteraction(TabletopStage stage, MapRoot map, AlignmentController alignment, Shader unlit)
        {
            var go = Child(stage.transform, "MapInteraction");
            var surface = go.AddComponent<MapSurface>();
            surface.stage = stage;
            surface.mapRoot = map.transform;

            // No pointing ray on the map: from a distance it picked buildings nobody meant (a pinch on a panel
            // or in mid-air landed wherever the ray happened to cross the map). A building is picked only by
            // bringing thumb and index finger to it and pinching (TouchPicker).
            var touchDot = Child(go.transform, "Touch Dot");
            Billboard(touchDot.transform, "Dot", Overlay(Mat("TouchDot", unlit, Cyan, Tex("shapes/circle-stroke.png"))), 0.016f, Vector3.zero);
            touchDot.SetActive(false);
            var touch = go.AddComponent<TouchPicker>();
            touch.surface = surface;
            touch.stage = stage;
            touch.alignment = alignment;
            touch.touchDot = touchDot.transform;
            var hands = RigHands();
            if (hands.Length > 0) touch.handA = hands[0];
            if (hands.Length > 1) touch.handB = hands[1];
        }

        static void BuildCredits(Transform panels, Material mat)
        {
            // Floats on the left under the Place panel, facing the user like the panels do.
            var strip = Quad(panels, "Map Credits", mat, 1f);
            Vector3 pos = new Vector3(-0.50f, 0.185f, -0.36f);
            strip.transform.localScale = new Vector3(0.36f, 0.072f, 1f);
            strip.transform.localPosition = pos;
            strip.transform.localRotation = Quaternion.LookRotation(pos - ReferenceEye, Vector3.up);
            var credits = strip.AddComponent<MapCredits>();
            credits.strip = strip.GetComponent<Renderer>();
            credits.width = 480;
            credits.height = 96;

            // A quiet navy surface behind the attribution, so it never floats over the room.
            var backing = Quad(strip.transform, "Backing", Mat("CreditsBacking", Shader.Find("CosmicFrame/UnlitTint"), PanelBg), 1f);
            backing.transform.localScale = new Vector3(1.08f, 1.3f, 1f);
            backing.transform.localPosition = new Vector3(0f, 0f, 0.002f);   // just behind the text
            backing.GetComponent<MeshRenderer>().sharedMaterial.renderQueue = 2990;

            // Direct from Google the credits are plain words, so they become a slim written footer under the
            // Move map / Map radius row instead of a strip: "Google Maps" (Google's exact words) and the data
            // providers of the tiles on show. Sizes here are in MapCredits.lineUnit (millimetres).
            var line = WorldText(strip.transform, "Credits Line", "Google Maps", 60f, TextPrimary, new Vector2(270f, 20f));
            line.textWrappingMode = TextWrappingModes.Normal;
            line.overflowMode = TextOverflowModes.Ellipsis;
            line.alignment = TextAlignmentOptions.Center;
            line.enableAutoSizing = true;
            line.fontSizeMin = 40f;
            line.fontSizeMax = 70f;
            line.lineSpacing = -10f;
            line.transform.localPosition = new Vector3(0f, 0f, -0.001f);
            credits.keys = MapKeysAsset();
            credits.line = line;
            line.gameObject.SetActive(false);   // MapCredits shows it once the credits are known
        }

        // ------------------------------------------------------------ layout

        /// <summary>Hands every panel to the layout, which sizes and places them from the map (see PanelLayout).</summary>
        static void WireLayout(Transform panels, TabletopStage stage)
        {
            var layout = panels.GetComponent<PanelLayout>();
            layout.stage = stage;
            layout.timeline = Rt(panels, "Timeline");
            layout.place = Rt(panels, "Places");
            layout.mapControls = Rt(panels, "Map Controls");
            layout.calendar = Rt(panels, "Calendar");
            layout.result = Rt(panels, "Result Card");
            layout.viewfinder = Rt(panels, "Viewfinder");
            layout.credits = panels.Find("Map Credits");
            layout.Apply();
            // The two side groups are moved by hand: pinch a panel and carry it (see PanelGrab). The timeline stays put.
            var grab = panels.gameObject.AddComponent<PanelGrab>();
            grab.layout = layout;
            var hands = RigHands();
            if (hands.Length > 0) grab.handA = hands[0];
            if (hands.Length > 1) grab.handB = hands[1];
            grab.groups = new[]
            {
                new PanelGrab.Group { wing = PanelLayout.Left, panels = new[] { layout.place, layout.mapControls, layout.calendar, MenuPanel() } },
                new PanelGrab.Group { wing = PanelLayout.Right, panels = new[] { layout.result, layout.viewfinder } },
            };
        }

        /// <summary>The menu panel: it sits in the Place panel's spot while open, so it carries the left group too.</summary>
        static RectTransform MenuPanel()
        {
            var menu = Object.FindAnyObjectByType<HandMenu>(FindObjectsInactive.Include);
            return menu != null && menu.panel != null ? (RectTransform)menu.panel.transform : null;
        }

        static RectTransform Rt(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (t == null) Debug.LogWarning("panel not found for layout: " + name);
            return t as RectTransform;
        }

        static void BuildScaler(PlanState plan, TabletopStage stage)
        {
            var go = Child(plan.transform, "Map Scaling");
            var scaler = go.AddComponent<DiscScaler>();
            scaler.stage = stage;
            var hands = RigHands();
            if (hands.Length > 0) scaler.handA = hands[0];
            if (hands.Length > 1) scaler.handB = hands[1];
            foreach (var touch in stage.GetComponentsInChildren<TouchPicker>(true)) touch.scaler = scaler;
        }

        // ------------------------------------------------------------ panels

        static Transform BuildPanels(PlanState plan, TabletopStage stage, AlignmentController alignment)
        {
            var group = Child(plan.transform, "Panels");
            group.AddComponent<PanelLayout>().stage = stage;
            group.AddComponent<UiToolkitPointerGuard>();   // see that class: without it no panel receives hand input
            group.transform.SetPositionAndRotation(stage.transform.position, stage.transform.rotation);

            BuildTimelineKit(group.transform, plan, alignment);
            BuildResultKit(group.transform, plan, alignment);
            return group.transform;
        }

        static void BuildTimeline(Transform group, PlanState plan, AlignmentController alignment)
        {
            var panel = Panel(group, "Timeline", 550, 140, new Vector3(0f, 0.07f, -0.56f), "panel-fill-r32", "panel-stroke-r32", 2f);
            var t = panel.gameObject.AddComponent<TimelinePanel>();
            t.plan = plan;
            t.alignment = alignment;

            t.timeText = Txt(panel, "Time", "18:00", FBig, TextPrimary, 16, 12, 96, 34, TextAlignmentOptions.Left, FontStyles.Bold);
            var dateBg = Control(panel, "Date Button", 115, 10, 290, CtlBig, PanelBgDense, ControlStroke);
            var dateOpen = Img(dateBg.rectTransform, "Open", Shape("pill-stroke"), Accent, 0, 0, 290, CtlBig, true, 64f / CtlBig);
            dateOpen.raycastTarget = false;
            dateOpen.gameObject.SetActive(false);
            var dateIcon = Img(dateBg.rectTransform, "Icon", Icon("calendar"), TextPrimary, 18, (CtlBig - 22f) * 0.5f, 22, 22, false, 1f);
            dateIcon.raycastTarget = false;
            t.dateText = Txt(dateBg.rectTransform, "Date", "Tue 24 Nov 2026", 13f, TextPrimary, 52, 9, 226, 20, TextAlignmentOptions.Left, FontStyles.Normal);
            t.utcText = Txt(dateBg.rectTransform, "Utc", "UTC+0:00", FCaption, TextSecondary, 52, 30, 226, 16, TextAlignmentOptions.Left, FontStyles.Normal);
            AsButton(dateBg);
            t.prevDayButton = StackButton(panel, "Previous day", "chevron-left", "–1 day", 414, 10, CtlBig);
            t.nextDayButton = StackButton(panel, "Next day", "chevron-right", "+1 day", 478, 10, CtlBig);
            t.minusButton = LabelButton(panel, "Minus one minute", "–1 min", 16, 76, CtlBig, CtlBig);
            t.plusButton = LabelButton(panel, "Plus one minute", "+1 min", 478, 76, CtlBig, CtlBig);

            // Scrubber: the whole 56 mm band takes the touch, the visible track is a thin line through it.
            const float bandW = 350f, bandH = CtlBig, lineY = 26.5f;
            var sliderRt = Rect(panel, "Scrubber", 100, 72, bandW, bandH);
            var hit = sliderRt.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            var track = Img(sliderRt, "Track", Shape("slider-track"), ControlStroke, 0, lineY, bandW, 3, true, 5f);
            track.raycastTarget = false;

            var fillArea = Rect(sliderRt, "Fill Area", 0, lineY, bandW, 3);
            var fill = Img(fillArea, "Fill", Shape("slider-track"), Accent, 0, 0, bandW, 3, true, 5f);
            fill.raycastTarget = false;

            var rail = Rect(sliderRt, "Window Rail", 0, lineY - 3.5f, bandW, 10);
            var badge = Img(rail, "Window", Shape("slider-track"), Amber, 0, 0, 24, 10, true, 1.6f);
            badge.raycastTarget = false;
            var brt = badge.rectTransform;
            brt.anchorMin = brt.anchorMax = new Vector2(0f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = Vector2.zero;
            t.windowBadge = brt;
            t.track = rail;

            // The handle is a full 56 mm touch area with a smaller visible knob in it.
            var area = Rect(sliderRt, "Handle Slide Area", 0, 0, bandW, bandH);
            var handle = Rect(area, "Handle", 0, 0, bandH, bandH);
            var handleHit = handle.gameObject.AddComponent<Image>();
            handleHit.color = new Color(1f, 1f, 1f, 0f);
            handle.anchorMin = new Vector2(0f, 0f);
            handle.anchorMax = new Vector2(0f, 1f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            var knob = Img(handle, "Knob", Shape("slider-knob"), Accent, 0, 0, 28, 28, false, 1f);
            knob.raycastTarget = false;
            var krt = knob.rectTransform;
            krt.anchorMin = krt.anchorMax = krt.pivot = new Vector2(0.5f, 0.5f);
            krt.anchoredPosition = new Vector2(0f, bandH * 0.5f - lineY - 1.5f);   // centred on the line

            var slider = sliderRt.gameObject.AddComponent<Slider>();
            slider.handleRect = handle;
            slider.fillRect = fill.rectTransform;
            slider.targetGraphic = knob;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1439f;
            slider.wholeNumbers = false;
            slider.value = plan.minuteOfDay;
            slider.transition = Selectable.Transition.ColorTint;
            slider.colors = Tints();
            handle.sizeDelta = new Vector2(bandH, 0f);          // the slider stretches the handle to the band height
            fill.rectTransform.sizeDelta = Vector2.zero;        // and the fill to the fill area
            t.slider = slider;

            Txt(panel, "Start", "00:00", FBody, TextSecondary, 60, 122, 80, 14, TextAlignmentOptions.Center, FontStyles.Normal);
            Txt(panel, "End", "24:00", FBody, TextSecondary, 410, 122, 80, 14, TextAlignmentOptions.Center, FontStyles.Normal);

            MakeInteractive(panel.gameObject);
        }

        static void BuildBodyToggle(Transform group, AlignmentController alignment)
        {
            var panel = Panel(group, "Sun Moon Toggle", 220, 65, new Vector3(-0.44f, 0.10f, -0.44f), "pill-fill", "pill-stroke", 1f);
            var b = panel.gameObject.AddComponent<BodyToggle>();
            b.alignment = alignment;
            b.sunButton = Segment(panel, "Sun", "sun", SunGold, 6.5f, out b.sunSelected, out b.sunLabel);
            b.moonButton = Segment(panel, "Moon", "moon", MoonSilver, 112f, out b.moonSelected, out b.moonLabel);
            b.sunSelected.SetActive(alignment.body == SkyBody.Sun);
            b.moonSelected.SetActive(alignment.body == SkyBody.Moon);
            MakeInteractive(panel.gameObject);
        }

        /// <summary>Half of the Sun / Moon switch. The selected half gets a tinted fill and a cyan outline.</summary>
        static Button Segment(RectTransform panel, string label, string icon, Color tint, float x, out GameObject selected, out TMP_Text text)
        {
            const float w = 101.5f, h = 52f;
            var hit = Img(panel, label, Shape("pill-fill"), new Color(1f, 1f, 1f, 0f), x, 6.5f, w, h, true, 64f / h);
            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.transition = Selectable.Transition.None;

            var sel = Img(hit.rectTransform, "Selected", Shape("pill-fill"), SelectedFill, 0, 0, w, h, true, 64f / h);
            sel.raycastTarget = false;
            var edge = Img(sel.rectTransform, "Edge", Shape("pill-stroke"), Accent, 0, 0, w, h, true, 64f / h);
            edge.raycastTarget = false;
            selected = sel.gameObject;

            var ic = Img(hit.rectTransform, "Icon", Icon(icon), tint, 14, (h - 22f) * 0.5f, 22, 22, false, 1f);
            ic.raycastTarget = false;
            text = Txt(hit.rectTransform, "Label", label, FBody, TextPrimary, 42, 0, w - 46, h, TextAlignmentOptions.Left, FontStyles.Normal);
            return button;
        }

        static void BuildResultCard(Transform group, PlanState plan, AlignmentController alignment)
        {
            var panel = Panel(group, "Result Card", 400, 426, new Vector3(0.52f, 0.24f, -0.30f), "panel-fill-r32", "panel-stroke-r32", 2f);
            var c = panel.gameObject.AddComponent<ResultCard>();
            c.plan = plan;
            c.alignment = alignment;
            c.amber = Amber; c.secondary = TextSecondary; c.danger = Danger;
            c.clockIcon = Icon("clock"); c.warningIcon = Icon("warning"); c.pinchIcon = Icon("hand-pinch");
            c.pinIcon = Icon("pin"); c.checkIcon = Icon("check"); c.saveSprite = Icon("save");

            // Reading order: alignment, time window, shooting position, lens, status, target height, actions.
            c.heading = Txt(panel, "Heading", "Pick a target", FHeading, TextPrimary, 16, 10, 256, 26, TextAlignmentOptions.Left, FontStyles.Bold);
            var badge = Img(panel, "Estimated", Shape("pill-fill"), new Color(Amber.r, Amber.g, Amber.b, 0.13f), 280, 10, 104, 26, true, 64f / 26f);
            badge.raycastTarget = false;
            Txt(badge.rectTransform, "Label", "Estimated", FCaption, Amber, 0, 0, 104, 26, TextAlignmentOptions.Center, FontStyles.Normal);
            c.estimatedBadge = badge.gameObject;
            badge.gameObject.SetActive(false);

            c.windowIcon = Img(panel, "Window Icon", c.pinchIcon, TextSecondary, 16, 47, 22, 22, false, 1f);
            c.windowIcon.raycastTarget = false;
            c.windowText = Txt(panel, "Window", "Point and pinch, or touch a building", FBig, TextSecondary, 45, 40, 339, 36, TextAlignmentOptions.Left, FontStyles.Bold);
            c.windowText.enableAutoSizing = true;      // the time window is short and shows big; the longer prompts shrink to fit
            c.windowText.fontSizeMin = 13f;
            c.windowText.fontSizeMax = FBig + 4f;

            var metrics = Rect(panel, "Metrics", 16, 84, 368, 44);
            c.metricsRow = metrics.gameObject;
            c.distanceValue = Metric(metrics, "From target", 0f, 120f);
            c.altitudeValue = Metric(metrics, "Altitude", 124f, 120f);
            c.bearingValue = Metric(metrics, "Bearing", 248f, 120f);
            metrics.gameObject.SetActive(false);
            c.message = Txt(panel, "Message", "", FBody, TextSecondary, 16, 86, 368, 44, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            c.message.textWrappingMode = TextWrappingModes.Normal;

            c.lens = Txt(panel, "Lens", "", FBody, TextPrimary, 16, 136, 368, 18, TextAlignmentOptions.Left, FontStyles.Normal);
            c.lensSub = Txt(panel, "Lens Camera", "", FCaption, TextSecondary, 16, 156, 368, 16, TextAlignmentOptions.Left, FontStyles.Normal);
            c.status = Txt(panel, "Status", "", FBody, TextSecondary, 16, 178, 368, 52, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            c.status.textWrappingMode = TextWrappingModes.Normal;

            // Target height: pointing gives the surface under the ray; these raise it to a known height
            // where the map is flat imagery (no 3D buildings), or fine-tune it elsewhere.
            var divider = Img(panel, "Divider", null, QuietStroke, 16, 235, 368, 1.2f, false, 1f);   // plain solid line
            divider.preserveAspect = false;
            divider.raycastTarget = false;
            var row = Rect(panel, "Height Row", 16, 242, 368, 48);
            c.heightDown5 = LabelButton(row, "Lower 5 m", "–5 m", 0, 0, Ctl, Ctl);
            c.heightDown1 = LabelButton(row, "Lower 1 m", "–1 m", 52, 0, Ctl, Ctl);
            c.heightCaption = Txt(row, "Caption", "Height above ground", FCaption, TextSecondary, 104, 4, 160, 16, TextAlignmentOptions.Center, FontStyles.Normal);
            c.heightValue = Txt(row, "Value", "–", FHeading, TextPrimary, 104, 20, 160, 26, TextAlignmentOptions.Center, FontStyles.Bold);
            c.heightUp1 = LabelButton(row, "Raise 1 m", "+1 m", 268, 0, Ctl, Ctl);
            c.heightUp5 = LabelButton(row, "Raise 5 m", "+5 m", 320, 0, Ctl, Ctl);

            // Actions. Row one works on the shot, row two on the target and the map.
            c.holdButton = ToggleButton(panel, "Hold", "Hold spot", "pin", 16, 306, 168, out c.holdOn, out c.holdIcon, out c.holdLabel);
            c.viewButton = PillButton(panel, "View", "View", "camera", 192, 306, 88, false);
            c.viewLabel = c.viewButton.GetComponentInChildren<TMP_Text>();
            c.saveButton = PillButton(panel, "Save", "Save", "save", 288, 306, 96, false);
            c.saveLabel = c.saveButton.GetComponentInChildren<TMP_Text>();
            c.saveIcon = c.saveButton.transform.Find("Icon").GetComponent<Image>();
            c.clearButton = PillButton(panel, "Clear", "Clear target", "close", 16, 362, 148, false);
            c.expandButton = PillButton(panel, "Expand", "Expand map", "expand", 172, 362, 212, true);
            c.expandButton.gameObject.SetActive(false);
            MakeInteractive(panel.gameObject);
        }

        /// <summary>A pill that stays on: tinted fill, cyan outline and a check while on.</summary>
        static Button ToggleButton(RectTransform parent, string name, string label, string icon, float x, float y, float w,
            out GameObject on, out Image iconImage, out TMP_Text text)
        {
            var bg = Control(parent, name, x, y, w, Ctl, PanelBgDense, ControlStroke);
            var sel = Img(bg.rectTransform, "On", Shape("pill-fill"), SelectedFill, 0, 0, w, Ctl, true, 64f / Ctl);
            sel.raycastTarget = false;
            var edge = Img(sel.rectTransform, "Edge", Shape("pill-stroke"), Accent, 0, 0, w, Ctl, true, 64f / Ctl);
            edge.raycastTarget = false;
            on = sel.gameObject;
            on.SetActive(false);
            iconImage = Img(bg.rectTransform, "Icon", Icon(icon), TextPrimary, 14, (Ctl - 22f) * 0.5f, 22, 22, false, 1f);
            iconImage.raycastTarget = false;
            text = Txt(bg.rectTransform, "Label", label, FBody, TextPrimary, 44, 0, w - 52, Ctl, TextAlignmentOptions.Left, FontStyles.Normal);
            return AsButton(bg);
        }

        // ------------------------------------------------------------ typing bar

        /// <summary>
        /// Shown while the system keyboard is open: the text being typed, large, in front of the user. The
        /// panels are hidden then, so without this nothing in the app would show what is being typed.
        /// </summary>
        static void BuildTypingBar(Transform parent, Transform panels)
        {
            var search = panels.GetComponentInChildren<PlaceSearch>(true);
            if (search == null) return;
            var bar = Panel(parent, "Typing Bar", 560, 150, Vector3.zero, "panel-fill-r32", "panel-stroke-r32", 2f);
            bar.localScale = Vector3.one * 0.0008f;
            var icon = Img(bar, "Icon", Icon("search"), TextSecondary, 26, 22, 22, 22, false, 1f);
            icon.raycastTarget = false;
            Txt(bar, "Title", "Search any place", 15f, TextSecondary, 58, 18, 300, 30, TextAlignmentOptions.Left, FontStyles.Normal);
            search.typingText = Txt(bar, "Typed", "", 34f, TextPrimary, 26, 52, 508, 50, TextAlignmentOptions.Left, FontStyles.Bold);
            search.typingText.richText = true;
            search.typingText.enableAutoSizing = true;       // a long place name shrinks to stay on one line
            search.typingText.fontSizeMin = 18f;
            search.typingText.fontSizeMax = 34f;
            search.typingText.overflowMode = TextOverflowModes.Ellipsis;
            Txt(bar, "Hint", "Press the tick on the keyboard to search", 15f, TextSecondary, 26, 108, 508, 26, TextAlignmentOptions.Left, FontStyles.Normal);
            foreach (var g in bar.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;   // only to be read
            search.typingBar = bar.gameObject;
            bar.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ calendar

        /// <summary>
        /// A month calendar on top of the Place panel, opened from the date on the timeline. Days are 48 mm
        /// round buttons; the chosen day is solid cyan, today has a cyan ring, moon days carry a small mark.
        /// </summary>
        static void BuildCalendar(Transform group, PlanState plan)
        {
            var host = Child(group, "Date Picker");
            var d = host.AddComponent<DatePicker>();
            d.plan = plan;
            Transform dateButton = group.Find("Timeline/Date Button");
            if (dateButton != null)
            {
                d.openButton = dateButton.GetComponent<Button>();
                d.openMark = dateButton.Find("Open").gameObject;
            }

            var panel = Panel(group, "Calendar", 400, 488, new Vector3(-0.57f, 0.75f, -0.18f), "panel-fill-r32", "panel-stroke-r32", 2f);
            d.window = panel.gameObject;

            d.prevButton = PillButton(panel, "Previous Month", "Oct", "chevron-left", 16, 12, 88, false);
            d.prevLabel = d.prevButton.GetComponentInChildren<TMP_Text>();
            d.monthLabel = Txt(panel, "Month", "November 2026", FHeading, TextPrimary, 108, 12, 184, Ctl, TextAlignmentOptions.Center, FontStyles.Bold);
            var nextBg = Control(panel, "Next Month", 296, 12, 88, Ctl, PanelBgDense, ControlStroke);
            d.nextLabel = Txt(nextBg.rectTransform, "Label", "Dec", FBody, TextPrimary, 8, 0, 36, Ctl, TextAlignmentOptions.Right, FontStyles.Normal);
            var nextIcon = Img(nextBg.rectTransform, "Icon", Icon("chevron-right"), TextPrimary, 52, (Ctl - 22f) * 0.5f, 22, 22, false, 1f);
            nextIcon.raycastTarget = false;
            d.nextButton = AsButton(nextBg);

            string[] weekdays = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
            for (int col = 0; col < 7; col++)
                Txt(panel, "Weekday " + weekdays[col], weekdays[col], FCaption, TextSecondary, 20 + 52 * col, 68, 48, 20, TextAlignmentOptions.Center, FontStyles.Normal);

            const int cells = 42;
            d.dayButtons = new Button[cells];
            d.dayLabels = new TMP_Text[cells];
            d.daySelected = new GameObject[cells];
            d.dayToday = new GameObject[cells];
            d.dayMoon = new Image[cells];
            d.fullMoonSprite = Shape("circle-fill");
            d.newMoonSprite = Shape("circle-stroke");
            d.dayInk = TextPrimary;
            d.selectedInk = new Color(PanelBg.r, PanelBg.g, PanelBg.b, 1f);
            d.fullMoonColor = MoonSilver;
            d.newMoonColor = TextSecondary;
            for (int i = 0; i < cells; i++)
            {
                float x = 20 + 52 * (i % 7), y = 92 + 52 * (i / 7);
                var bg = Img(panel, "Day " + (i + 1), Shape("pill-fill"), PanelBgDense, x, y, Ctl, Ctl, true, 64f / Ctl);
                var button = bg.gameObject.AddComponent<Button>();
                button.targetGraphic = bg;
                button.colors = Tints();
                var sel = Img(bg.rectTransform, "Selected", Shape("pill-fill"), Accent, 0, 0, Ctl, Ctl, true, 64f / Ctl);
                sel.raycastTarget = false;
                sel.gameObject.SetActive(false);
                var today = Img(bg.rectTransform, "Today", Shape("pill-stroke"), Accent, 0, 0, Ctl, Ctl, true, 64f / Ctl);
                today.raycastTarget = false;
                today.gameObject.SetActive(false);
                d.dayLabels[i] = Txt(bg.rectTransform, "Label", "", 14f, TextPrimary, 0, 11, Ctl, 24, TextAlignmentOptions.Center, FontStyles.Normal);
                var moon = Img(bg.rectTransform, "Moon", d.fullMoonSprite, MoonSilver, 19.5f, 35, 9, 9, false, 1f);
                moon.raycastTarget = false;
                moon.gameObject.SetActive(false);
                d.dayButtons[i] = button;
                d.daySelected[i] = sel.gameObject;
                d.dayToday[i] = today.gameObject;
                d.dayMoon[i] = moon;
            }

            d.todayButton = PillButton(panel, "Today", "Today", "calendar", 16, 416, 176, false);
            d.doneButton = PillButton(panel, "Done", "Done", "check", 200, 416, 184, true);

            // What the marks mean, so no mark has to be guessed.
            float lx = 16;
            foreach (var item in new[] { ("Today", "pill-stroke", Accent), ("Full moon", "circle-fill", MoonSilver), ("New moon", "circle-stroke", TextSecondary) })
            {
                var glyph = Img(panel, "Legend " + item.Item1, Shape(item.Item2), item.Item3, lx, 470.5f, 10, 10, item.Item2 == "pill-stroke", 6.4f);
                glyph.raycastTarget = false;
                Txt(panel, "Legend Label " + item.Item1, item.Item1, FCaption, TextSecondary, lx + 15, 466, 100, 18, TextAlignmentOptions.Left, FontStyles.Normal);
                lx += item.Item1.Length * 6.2f + 44;
            }

            MakeInteractive(panel.gameObject);
            panel.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ saved plans

        /// <summary>
        /// The saved plans list. It takes the whole Place panel when opened: Back and a title, three
        /// plans with a Delete button each, and paging underneath.
        /// </summary>
        static void BuildSavedList(RectTransform whole, GameObject browse, Button openButton, AlignmentController alignment)
        {
            var saved = Rect(whole, "Saved", 0, 0, 400, 314);
            var s = whole.gameObject.AddComponent<SavedPlans>();
            s.alignment = alignment;
            s.browseGroup = browse;
            s.savedGroup = saved.gameObject;
            s.openButton = openButton;
            s.backButton = PillButton(saved, "Back", "Back", "chevron-left", 16, 10, 88, false);
            Txt(saved, "Title", "Saved plans", FHeading, TextPrimary, 112, 10, 272, Ctl, TextAlignmentOptions.Left, FontStyles.Bold);

            const int rows = 3;
            const float rowH = 56f, rowW = 288f;
            s.rowButtons = new Button[rows];
            s.rowTitles = new TMP_Text[rows];
            s.rowSubtitles = new TMP_Text[rows];
            s.rowCurrent = new GameObject[rows];
            s.deleteButtons = new Button[rows];
            for (int i = 0; i < rows; i++)
            {
                float y = 66 + 60 * i;
                var bg = Control(saved, "Plan " + (i + 1), 16, y, rowW, rowH, PanelBgDense, ControlStroke);
                var current = Img(bg.rectTransform, "Current", Shape("pill-stroke"), Accent, 0, 0, rowW, rowH, true, 64f / rowH);
                current.raycastTarget = false;
                current.gameObject.SetActive(false);
                s.rowTitles[i] = Txt(bg.rectTransform, "Title", "", FBody, TextPrimary, 24, 9, rowW - 44, 20, TextAlignmentOptions.Left, FontStyles.Bold);
                s.rowTitles[i].overflowMode = TextOverflowModes.Ellipsis;
                s.rowSubtitles[i] = Txt(bg.rectTransform, "Subtitle", "", FCaption, TextSecondary, 24, 30, rowW - 44, 16, TextAlignmentOptions.Left, FontStyles.Normal);
                s.rowSubtitles[i].overflowMode = TextOverflowModes.Ellipsis;
                s.rowButtons[i] = AsButton(bg);
                s.rowCurrent[i] = current.gameObject;
                s.deleteButtons[i] = LabelButton(saved, "Delete " + (i + 1), "Delete", 312, y, 72, rowH);
                bg.gameObject.SetActive(false);
                s.deleteButtons[i].gameObject.SetActive(false);
            }
            s.emptyLabel = Txt(saved, "Empty", "No saved plans yet.\nUse Save on the result card.", FBody, TextSecondary, 16, 110, 368, 60, TextAlignmentOptions.Center, FontStyles.Normal);
            s.emptyLabel.textWrappingMode = TextWrappingModes.Normal;

            s.prevButton = LabelButton(saved, "Previous Page", "Previous", 16, 250, 104, Ctl);
            s.pageLabel = Txt(saved, "Page", "1 of 1", FBody, TextSecondary, 128, 250, 144, Ctl, TextAlignmentOptions.Center, FontStyles.Normal);
            s.nextButton = LabelButton(saved, "Next Page", "Next", 280, 250, 104, Ctl);
            var undoBg = Control(saved, "Undo", 128, 250, 144, Ctl, SelectedFill, Accent);
            Txt(undoBg.rectTransform, "Label", "Undo delete", FBody, TextPrimary, 0, 0, 144, Ctl, TextAlignmentOptions.Center, FontStyles.Normal);
            s.undoButton = AsButton(undoBg);
            undoBg.gameObject.SetActive(false);
            saved.gameObject.SetActive(false);
        }

        /// <summary>Keeps the saved plans on the headset and puts one back on the table.</summary>
        static void BuildStore(Transform panels, PlanState plan, AlignmentController alignment)
        {
            var go = Child(plan.transform, "Plan Store");
            var store = go.AddComponent<PlanStore>();
            store.plan = plan;
            store.alignment = alignment;
            store.viewfinder = Object.FindAnyObjectByType<Viewfinder>(FindObjectsInactive.Include);
            store.tiles = Object.FindAnyObjectByType<MapTiles>(FindObjectsInactive.Include);
            var card = panels.GetComponentInChildren<ResultCard>(true);
            if (card != null) card.store = store;
            var list = panels.GetComponentInChildren<SavedPlans>(true);
            if (list != null) list.store = store;
        }

        // ------------------------------------------------------------ viewfinder

        const string MapLayerName = "Map";

        /// <summary>The layer the map is drawn on. Added to the project the first time.</summary>
        static int MapLayer()
        {
            int layer = LayerMask.NameToLayer(MapLayerName);
            if (layer >= 0) return layer;
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var slot = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(slot.stringValue)) continue;
                slot.stringValue = MapLayerName;
                tags.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                return i;
            }
            Debug.LogWarning("no free layer for the map; the viewfinder will also show the table's markers");
            return 0;
        }

        /// <summary>
        /// The shot as the camera would see it: a camera on the map at the standing spot, and a window on top
        /// of the result card that shows its picture, with a choice of lens.
        /// </summary>
        static void BuildViewfinder(Transform group, PlanState plan, TabletopStage stage, MapRoot map,
            AlignmentController alignment, SkyDome dome, Shader unlit)
        {
            int mapLayer = MapLayer();
            var go = Child(stage.transform, "Viewfinder");
            var v = go.AddComponent<Viewfinder>();
            v.plan = plan; v.map = map; v.alignment = alignment; v.dome = dome;
            v.tileset = Object.FindAnyObjectByType<Cesium3DTileset>(FindObjectsInactive.Include);

            var camGo = Child(go.transform, "Camera");
            camGo.layer = mapLayer;
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << mapLayer;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.depth = -10;
            var data = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.requiresColorOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
            data.requiresDepthOption = UnityEngine.Rendering.Universal.CameraOverrideOption.Off;
            v.viewCamera = cam;

            v.sunMaterial = Mat("ViewSun", unlit, Color.white, Tex("shapes/circle-fill.png"));
            v.glowMaterial = Mat("ViewGlow", unlit, Color.white, Tex("shapes/soft-glow.png"));
            v.glowMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);   // light adds up
            v.glareMaterial = Mat("ViewGlare", unlit, Color.white, Tex("shapes/soft-glow.png"));
            v.glareMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            v.glareMaterial.SetFloat("_ZTest", (float)CompareFunction.Always);
            EditorUtility.SetDirty(v.glareMaterial);
            v.groundMaterial = Mat("ViewGround", unlit, Color.white);
            v.moonMaterial = Mat("ViewMoon", Shader.Find("CosmicFrame/MoonDisc"), Color.white, Tex("sky/moon-albedo.png"));
            foreach (var m in new[] { v.sunMaterial, v.glowMaterial, v.groundMaterial, v.moonMaterial }) EditorUtility.SetDirty(m);

            // The window, from the UI kit.
            BuildViewfinderKit(group, v, Mat("ViewfinderImage", Shader.Find("CosmicFrame/OpaqueImage"), Color.white));
            var resultCard = group.GetComponentInChildren<ResultCard>(true);
            if (resultCard != null) resultCard.viewfinder = v;
            if (resultCard != null) return;

            // Window: title, the picture (3:2, like the sensor), the lens choice.
            const float imgW = 368f, imgH = 245f, imgY = 60f, lensY = imgY + imgH + 8f;
            var panel = Panel(group, "Viewfinder", 400, lensY + Ctl + 8f, new Vector3(0.52f, 0.75f, -0.30f), "panel-fill-r32", "panel-stroke-r32", 2f);
            Txt(panel, "Title", "Viewfinder", FHeading, TextPrimary, 16, 10, 256, 24, TextAlignmentOptions.Left, FontStyles.Bold);
            v.caption = Txt(panel, "Caption", "", FCaption, TextSecondary, 16, 36, 272, 16, TextAlignmentOptions.Left, FontStyles.Normal);
            v.caption.overflowMode = TextOverflowModes.Ellipsis;
            v.closeButton = PillButton(panel, "Close", "Close", "close", 296, 6, 88, false);

            var frame = Img(panel, "Frame", Shape("panel-fill-r16"), Color.black, 16, imgY, imgW, imgH, true, 2f);
            frame.raycastTarget = false;
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var pictureRt = Rect(frame.rectTransform, "Picture", 0, 0, imgW, imgH);
            var picture = pictureRt.gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            picture.color = Color.white;
            var imageMat = Mat("ViewfinderImage", Shader.Find("CosmicFrame/OpaqueImage"), Color.white);
            picture.material = imageMat;
            v.image = picture;

            var notice = Rect(frame.rectTransform, "Notice", 0, 0, imgW, imgH);
            var shade = notice.gameObject.AddComponent<Image>();
            shade.color = new Color(PanelBg.r, PanelBg.g, PanelBg.b, 1f);
            shade.raycastTarget = false;
            v.message = Txt(notice, "Message", "", FHeading, TextSecondary, 24, 0, imgW - 48, imgH, TextAlignmentOptions.Center, FontStyles.Normal);
            v.message.textWrappingMode = TextWrappingModes.Normal;
            v.messageGroup = notice.gameObject;
            notice.gameObject.SetActive(false);

            var edge = Img(panel, "Frame Edge", Shape("panel-stroke-r16"), QuietStroke, 16, imgY, imgW, imgH, true, 2f);
            edge.raycastTarget = false;

            // Said on the picture itself when something stands between the standing spot and the target.
            var warn = Img(panel, "Blocked", Shape("pill-fill"), new Color(PanelBg.r, PanelBg.g, PanelBg.b, 0.94f), 24, imgY + imgH - 48, 352, 40, true, 64f / 40f);
            warn.raycastTarget = false;
            var warnIcon = Img(warn.rectTransform, "Icon", Icon("warning"), Amber, 14, 10, 20, 20, false, 1f);
            warnIcon.raycastTarget = false;
            v.warningText = Txt(warn.rectTransform, "Label", "", FBody, Amber, 44, 0, 296, 40, TextAlignmentOptions.Left, FontStyles.Normal);
            v.warning = warn.gameObject;
            warn.gameObject.SetActive(false);

            const float lensW = 86f, lensPitch = 94f;
            v.lensButtons = new Button[v.lensMm.Length];
            v.lensSelected = new GameObject[v.lensMm.Length];
            for (int i = 0; i < v.lensMm.Length; i++)
            {
                string label = Mathf.RoundToInt(v.lensMm[i]) + " mm";
                var button = LabelButton(panel, "Lens " + label, label, 16 + i * lensPitch, lensY, lensW, Ctl);
                // Selected lens: tinted fill and cyan outline, under the label.
                var mark = Img((RectTransform)button.transform, "Selected", Shape("pill-fill"), SelectedFill, 0, 0, lensW, Ctl, true, 64f / Ctl);
                mark.raycastTarget = false;
                var markEdge = Img(mark.rectTransform, "Edge", Shape("pill-stroke"), Accent, 0, 0, lensW, Ctl, true, 64f / Ctl);
                markEdge.raycastTarget = false;
                mark.transform.SetSiblingIndex(1);
                mark.gameObject.SetActive(i == v.lens);
                v.lensButtons[i] = button;
                v.lensSelected[i] = mark.gameObject;
            }

            MakeInteractive(panel.gameObject);
            v.window = panel.gameObject;
            panel.gameObject.SetActive(false);

            var card = group.GetComponentInChildren<ResultCard>(true);
            if (card != null) card.viewfinder = v;
        }

        /// <summary>A small caption with a bold value under it, one column of the shooting-position row.</summary>
        static TMP_Text Metric(RectTransform row, string caption, float x, float w)
        {
            Txt(row, caption, caption, FCaption, TextSecondary, x, 0, w, 16, TextAlignmentOptions.Left, FontStyles.Normal);
            return Txt(row, caption + " Value", "", FHeading, TextPrimary, x, 17, w, 26, TextAlignmentOptions.Left, FontStyles.Bold);
        }

        static void BuildRadius(Transform group, PlanState plan)
        {
            var panel = Panel(group, "Area Radius", 250, 65, new Vector3(0.44f, 0.10f, -0.44f), "pill-fill", "pill-stroke", 1f);
            var r = panel.gameObject.AddComponent<RadiusControl>();
            r.plan = plan;
            r.smallerButton = IconButton(panel, "Smaller area", "minus", 6.5f, 6.5f, 52);
            Txt(panel, "Caption", "Map radius", FCaption, TextSecondary, 62, 9, 126, 16, TextAlignmentOptions.Center, FontStyles.Normal);
            r.label = Txt(panel, "Label", "1 km", 15f, TextPrimary, 62, 26, 126, 28, TextAlignmentOptions.Center, FontStyles.Bold);
            r.largerButton = IconButton(panel, "Larger area", "plus", 191.5f, 6.5f, 52);
            MakeInteractive(panel.gameObject);
        }

        /// <summary>
        /// Poke with a fingertip and point with a controller ray (PICO): the canvas takes tracked-device
        /// raycasts from XR Interaction Toolkit's XRUIInputModule, fed by SpatialUiPointer.
        /// The plain GraphicRaycaster stays for the mouse in the Editor.
        /// </summary>
        static void MakeInteractive(GameObject canvas)
        {
            if (canvas.GetComponent<TrackedDeviceGraphicRaycaster>() == null) canvas.AddComponent<TrackedDeviceGraphicRaycaster>();
            var c = canvas.GetComponent<Canvas>();
            if (c != null && c.worldCamera == null) c.worldCamera = Camera.main;
        }

        // ------------------------------------------------------------ sounds

        static void BuildSfx(PlanState plan, AlignmentController alignment)
        {
            var go = Child(plan.transform, "Sfx");
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0.8f;   // Sfx.Volume takes over at run time
            var s = go.AddComponent<Sfx>();
            s.source = src;
            s.plan = plan;
            s.alignment = alignment;
            s.tap = Clip("sfx_tap"); s.tick = Clip("sfx_tick"); s.select = Clip("sfx_select");
            s.align = Clip("sfx_align"); s.expand = Clip("sfx_expand");
        }

        // ------------------------------------------------------------ callout, grab bars

        /// <summary>"Shoot from here" with distance and height, above the standing figure, drawn over the buildings.</summary>
        static void BuildStandCallout(Transform stand, AlignmentController alignment, Shader unlit)
        {
            var go = Child(stand, "Callout");
            go.transform.localPosition = new Vector3(0f, 0.09f, 0f);
            go.transform.localScale = Vector3.one * 1.4f;   // readable from the seat, not only up close
            go.AddComponent<FaceViewer>();

            var back = Quad(go.transform, "Backing", Overlay(Mat("CalloutBacking", unlit, new Color(PanelBg.r, PanelBg.g, PanelBg.b, 0.92f), Tex("shapes/pill-fill.png"))), 1f);
            back.transform.localScale = new Vector3(0.15f, 0.05f, 1f);
            back.transform.localPosition = new Vector3(0f, 0f, 0.001f);   // just behind the words

            var text = WorldText(go.transform, "Label", "Shoot from here", 0.16f, TextPrimary, new Vector2(0.14f, 0.045f));
            text.fontStyle = FontStyles.Bold;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.lineSpacing = -12f;
            string inkPath = $"{MatDir}/CalloutTextOnTop.mat";
            var ink = AssetDatabase.LoadAssetAtPath<Material>(inkPath);
            if (ink == null)
            {
                ink = new Material(text.fontSharedMaterial);
                AssetDatabase.CreateAsset(ink, inkPath);
            }
            ink.shader = Shader.Find("TextMeshPro/Distance Field Overlay");
            ink.renderQueue = 3110;   // after its backing
            EditorUtility.SetDirty(ink);
            text.fontSharedMaterial = ink;

            var c = go.AddComponent<StandCallout>();
            c.alignment = alignment;
            c.label = text;
            c.normalInk = TextPrimary;
            c.warnInk = Amber;
        }

        // ------------------------------------------------------------ music, hand menu, walkthrough

        /// <summary>Quiet looping background music. Stays silent if the project has no music clip yet.</summary>
        static Music BuildMusic(PlanState plan, TablePlacement placement)
        {
            var go = Child(plan.transform, "Music");
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
            src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/music_ambient.ogg");
            if (src.clip == null) src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/music_ambient.wav");
            if (src.clip == null) src.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/music_ambient.mp3");
            var m = go.AddComponent<Music>();
            m.source = src;
            m.placement = placement;
            return m;
        }

        /// <summary>
        /// The app menu, opened with the left-hand menu gesture (Meta's convention for an app menu with hands).
        /// Sound and music levels, replaying the walkthrough, moving the map. It opens straight ahead within
        /// reach, and a dark sheet behind it dims the app and the room, as the headset's own menu does.
        /// </summary>
        static HandMenu BuildHandMenu(PlanState plan, TablePlacement placement, Shader unlit)
        {
            var root = Child(plan.transform, "Menu");
            var menu = root.AddComponent<HandMenu>();
            menu.placement = placement;

            // The dimming sheet: drawn after the sky overlays and before the menu, whatever is behind it.
            var scrimMat = Mat("MenuScrim", unlit, new Color(0.02f, 0.04f, 0.08f, 0.72f));
            if (scrimMat.HasProperty("_ZTest")) scrimMat.SetFloat("_ZTest", (float)CompareFunction.Always);
            scrimMat.renderQueue = 3400;
            EditorUtility.SetDirty(scrimMat);
            var scrim = Quad(root.transform, "Scrim", scrimMat, 6f);
            scrim.SetActive(false);
            menu.scrim = scrim;

            const float W = 340f, H = 448f;
            var panel = Panel(root.transform, "Hand Menu", W, H, Vector3.zero, "panel-fill-r32", "panel-stroke-r32", 2f);
            panel.localScale = Vector3.one * 0.00075f;   // opens within reach, so a little smaller than the wings
            // Fully opaque: this panel stands in front of everything and must not let the room show through.
            var back = panel.Find("Background").GetComponent<Image>();
            back.color = new Color(PanelBg.r, PanelBg.g, PanelBg.b, 1f);
            menu.panel = panel.gameObject;

            Txt(panel, "Title", "Menu", FTitle, TextPrimary, 20, 18, 200, 26, TextAlignmentOptions.Left, FontStyles.Bold);
            menu.closeButton = IconButton(panel, "Close", "close", W - 18 - 44, 12, 44);

            Level(panel, "Sound", 66, out menu.sfxToggle, out menu.sfxToggleLabel, out menu.sfxDown, out menu.sfxUp, out menu.sfxFill);
            Level(panel, "Music", 152, out menu.musicToggle, out menu.musicToggleLabel, out menu.musicDown, out menu.musicUp, out menu.musicFill);
            menu.barWidth = 120f;

            var rule = Img(panel, "Rule", Shape("pill-fill"), QuietStroke, 20, 240, W - 40, 1.5f, true, 1f);
            rule.raycastTarget = false;
            menu.tutorialButton = PillButton(panel, "Replay guide", "Replay the guide", "play", 20, 252, W - 40, false);
            menu.moveButton = PillButton(panel, "Move map", "Move the map", "hand-pinch", 20, 308, W - 40, false);
            menu.resetPanelsButton = PillButton(panel, "Reset panels", "Put the panels back", "layers", 20, 364, W - 40, false);
            Txt(panel, "Version", "SkyFrame " + PlayerSettings.bundleVersion, FCaption, TextSecondary, 20, 420, W - 40, 16, TextAlignmentOptions.Center, FontStyles.Normal);

            MakeInteractive(panel.gameObject);
            OnTop(panel.gameObject);
            panel.gameObject.SetActive(false);
            return menu;
        }

        /// <summary>
        /// Makes a panel draw over everything else. The sun path, the hour labels and the sight line are drawn
        /// through the map on purpose, so without this they would also show through a menu held in front of them.
        /// </summary>
        static void OnTop(GameObject canvas)
        {
            const int Queue = 3500;   // after the sky overlays (3100)
            string uiPath = $"{MatDir}/UiOnTop.mat";
            var ui = AssetDatabase.LoadAssetAtPath<Material>(uiPath);
            if (ui == null)
            {
                ui = new Material(Shader.Find("UI/Default"));
                AssetDatabase.CreateAsset(ui, uiPath);
            }
            ui.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            ui.renderQueue = Queue;
            EditorUtility.SetDirty(ui);

            Material ink = null;
            foreach (var g in canvas.GetComponentsInChildren<Graphic>(true))
            {
                if (g is TMP_Text text)
                {
                    if (ink == null)
                    {
                        string inkPath = $"{MatDir}/UiTextOnTop.mat";
                        ink = AssetDatabase.LoadAssetAtPath<Material>(inkPath);
                        if (ink == null)
                        {
                            ink = new Material(text.fontSharedMaterial);
                            AssetDatabase.CreateAsset(ink, inkPath);
                        }
                        ink.shader = Shader.Find("TextMeshPro/Distance Field Overlay");
                        ink.renderQueue = Queue;
                        EditorUtility.SetDirty(ink);
                    }
                    text.fontSharedMaterial = ink;
                }
                else g.material = ui;
            }
        }

        /// <summary>One level row of the menu: a caption, an On/Off switch, and minus / bar / plus.</summary>
        static void Level(RectTransform panel, string caption, float y, out Button toggle, out TMP_Text toggleLabel,
            out Button down, out Button up, out RectTransform fill)
        {
            Txt(panel, caption + " Caption", caption, FHeading, TextPrimary, 20, y, 200, 22, TextAlignmentOptions.Left, FontStyles.Normal);
            float cy = y + 28f;
            toggle = LabelButton(panel, caption + " Switch", "On", 20, cy, 64, 44);
            toggleLabel = toggle.GetComponentInChildren<TMP_Text>();
            down = IconButton(panel, caption + " Down", "minus", 94, cy, 44);
            var track = Control(panel, caption + " Track", 148, cy + 16, 120, 12, PanelBgDense, QuietStroke);
            track.raycastTarget = false;
            var bar = Img(track.rectTransform, "Fill", Shape("pill-fill"), Accent, 0, 0, 120, 12, true, 64f / 12f);
            bar.raycastTarget = false;
            fill = bar.rectTransform;
            up = IconButton(panel, caption + " Up", "plus", 278, cy, 44);
        }

        // ------------------------------------------------------------ placement, places, diagnostics

        /// <summary>The two tracked hands (left, right) on the PICO rig, made by SceneBuilder.EnsureRig.</summary>
        static Hand[] RigHands()
        {
            var go = GameObject.Find(SceneBuilder.HandsObject);
            return go != null ? go.GetComponents<Hand>() : new Hand[0];
        }

        static TextMeshPro WorldText(Transform parent, string name, string text, float size, Color color, Vector2 box)
        {
            var go = Child(parent, name);
            var t = go.AddComponent<TextMeshPro>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.rectTransform.sizeDelta = box;
            return t;
        }

        static TablePlacement BuildPlacement(PlanState plan, TabletopStage stage, Shader unlit)
        {
            var go = Child(plan.transform, "Placement");
            var p = go.AddComponent<TablePlacement>();
            p.stage = stage;
            var hands = RigHands();
            if (hands.Length > 0) p.handA = hands[0];
            if (hands.Length > 1) p.handB = hands[1];

            p.hint = WorldText(go.transform, "Hint", "Rest both hands flat on the table\nto place the map there", 0.3f, TextPrimary, new Vector2(0.7f, 0.2f));
            p.hint.transform.position = stage.transform.position + new Vector3(0f, 0.35f, -0.2f);
            var ring = Quad(go.transform, "Placement Ring", Overlay(Mat("PlacementRing", unlit, Cyan, Tex("shapes/ring-thick.png"))), 0.3f);
            ring.SetActive(false);
            p.ring = ring.transform;
            return p;
        }

        static void BuildMoveButton(Transform panels, TablePlacement placement)
        {
            var panel = Panel(panels, "Move Map", 140, 65, new Vector3(-0.44f, 0.03f, -0.53f), "pill-fill", "pill-stroke", 1f);
            var button = PillButton(panel, "Move", "Move map", "hand-pinch", 6.5f, 8.5f, 127, false);
            UnityEditor.Events.UnityEventTools.AddPersistentListener(button.onClick, placement.Toggle);
            MakeInteractive(panel.gameObject);
        }

        static void BuildPlacePicker(Transform panels, PlanState plan, AlignmentController alignment)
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

            var panel = Panel(panels, "Places", 400, 314, new Vector3(-0.57f, 0.42f, -0.18f), "panel-fill-r32", "panel-stroke-r32", 2f);
            var picker = panel.gameObject.AddComponent<PlacePicker>();
            picker.plan = plan;
            picker.alignment = alignment;
            picker.presets = presets;
            picker.buttons = new Button[presets.Length];
            picker.selectedMarks = new Graphic[presets.Length];

            Color promptInk = TextSecondary;
            var whole = panel;
            panel = Rect(whole, "Browse", 0, 0, 400, 314);
            Txt(panel, "Title", "Place", FHeading, TextPrimary, 16, 7, 120, 26, TextAlignmentOptions.Left, FontStyles.Bold);
            var credit = Txt(panel, "Attribution", "", 7f, TextSecondary, 150, 14, 234, 12, TextAlignmentOptions.Right, FontStyles.Normal);
            credit.overflowMode = TextOverflowModes.Ellipsis;

            // Search field: a tap opens the headset's system keyboard.
            var field = Img(panel, "Search", Shape("pill-fill"), PanelBgDense, 16, 36, 368, Ctl, true, 64f / Ctl);
            var fieldButton = field.gameObject.AddComponent<Button>();
            fieldButton.targetGraphic = field;
            fieldButton.colors = Tints();
            var fieldEdge = Img(field.rectTransform, "Edge", Shape("pill-stroke"), ControlStroke, 0, 0, 368, Ctl, true, 64f / Ctl);
            fieldEdge.raycastTarget = false;
            var glass = Img(field.rectTransform, "Icon", Icon("search"), TextSecondary, 14, 12, 24, 24, false, 1f);
            glass.raycastTarget = false;
            var query = Txt(field.rectTransform, "Query", "Search any place", FBody, promptInk, 48, 0, 272, Ctl, TextAlignmentOptions.Left, FontStyles.Normal);
            query.overflowMode = TextOverflowModes.Ellipsis;
            var clear = IconButton(field.rectTransform, "Clear", "close", 324, 4, 40);
            clear.gameObject.SetActive(false);

            // Landmarks in three columns, shown until a search is made. Every one has a quiet outline;
            // the current one gets a cyan outline and a check.
            const float colW = 117.33f, colPitch = 125.33f, rowPitch = 52f;
            var grid = Rect(panel, "Presets", 0, 92, 400, 152);
            for (int i = 0; i < presets.Length; i++)
            {
                float x = 16 + (i % 3) * colPitch, y = (i / 3) * rowPitch;
                var bg = Img(grid, presets[i].label, Shape("pill-fill"), PanelBgDense, x, y, colW, Ctl, true, 64f / Ctl);
                var button = bg.gameObject.AddComponent<Button>();
                button.targetGraphic = bg;
                button.colors = Tints();
                var quiet = Img(bg.rectTransform, "Edge", Shape("pill-stroke"), QuietStroke, 0, 0, colW, Ctl, true, 64f / Ctl);
                quiet.raycastTarget = false;
                Txt(bg.rectTransform, "Label", presets[i].label, FPreset, TextPrimary, 14, 0, colW - 18, Ctl, TextAlignmentOptions.Center, FontStyles.Normal);
                var mark = Img(bg.rectTransform, "Selected", Shape("pill-stroke"), Accent, 0, 0, colW, Ctl, true, 64f / Ctl);
                mark.raycastTarget = false;
                var check = Img(mark.rectTransform, "Check", Icon("check"), Accent, 5, (Ctl - 12f) * 0.5f, 12, 12, false, 1f);
                check.raycastTarget = false;
                mark.gameObject.SetActive(false);
                picker.buttons[i] = button;
                picker.selectedMarks[i] = mark;
            }

            // Search results take the place of the landmarks.
            const int resultRows = 3;
            var results = Rect(panel, "Results", 0, 92, 400, 152);
            var search = whole.gameObject.AddComponent<PlaceSearch>();
            search.plan = plan;
            search.alignment = alignment;
            search.tileset = Object.FindAnyObjectByType<Cesium3DTileset>(FindObjectsInactive.Include);
            search.keys = MapKeysAsset();
            search.searchButton = fieldButton;
            search.queryLabel = query;
            search.clearButton = clear;
            search.presetsGroup = grid.gameObject;
            search.resultsGroup = results.gameObject;
            search.normalInk = TextPrimary;
            search.chosenInk = Accent;
            search.promptInk = promptInk;
            search.attributionLabel = credit;
            search.layout = panels.GetComponent<PanelLayout>();
            search.resultButtons = new Button[resultRows];
            search.resultLabels = new TMP_Text[resultRows];
            for (int i = 0; i < resultRows; i++)
            {
                var bg = Img(results, "Result " + (i + 1), Shape("pill-fill"), PanelBgDense, 16, i * rowPitch, 368, Ctl, true, 64f / Ctl);
                var button = bg.gameObject.AddComponent<Button>();
                button.targetGraphic = bg;
                button.colors = Tints();
                var edge = Img(bg.rectTransform, "Edge", Shape("pill-stroke"), ControlStroke, 0, 0, 368, Ctl, true, 64f / Ctl);
                edge.raycastTarget = false;
                var label = Txt(bg.rectTransform, "Label", "", FCaption, TextPrimary, 20, 0, 328, Ctl, TextAlignmentOptions.Left, FontStyles.Normal);
                label.overflowMode = TextOverflowModes.Ellipsis;
                search.resultButtons[i] = button;
                search.resultLabels[i] = label;
                bg.gameObject.SetActive(false);
            }
            var status = Txt(results, "Status", "", FBody, TextSecondary, 20, 10, 360, 60, TextAlignmentOptions.Top, FontStyles.Normal);
            status.textWrappingMode = TextWrappingModes.Normal;
            search.statusLabel = status;
            results.gameObject.SetActive(false);

            picker.centreOnTargetButton = PillButton(panel, "Centre", "Centre on target", "target", 16, 252, 180, false);
            var openSaved = PillButton(panel, "Saved Plans", "Saved plans", "save", 204, 252, 180, false);
            BuildSavedList(whole, panel.gameObject, openSaved, alignment);
            MakeInteractive(whole.gameObject);
        }

        static PlacePicker.Preset Place(string label, string name, double lat, double lon, string tz, float utc) =>
            new PlacePicker.Preset { label = label, placeName = name, latitude = lat, longitude = lon, timeZoneId = tz, utcOffsetHours = utc };

        static void BuildDiagnostics(Transform panels)
        {
            var go = Child(panels, "Input Diagnostics");
            var d = go.AddComponent<InputDiagnostics>();
            var hands = RigHands();
            if (hands.Length > 0) d.handA = hands[0];
            if (hands.Length > 1) d.handB = hands[1];
            Vector3 pos = new Vector3(0f, 0.30f, 0.46f);   // behind the disc, facing the user
            var label = WorldText(go.transform, "Readout", "input…", 0.2f, Amber, new Vector2(1.0f, 0.1f));
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.LookRotation(pos - ReferenceEye, Vector3.up);
            d.label = label;
            label.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ helpers

        static Color Hex(string rrggbbaa)
        {
            ColorUtility.TryParseHtmlString("#" + rrggbbaa, out Color c);
            return c;
        }

        static void Remove(Transform parent, string name)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
                if (parent.GetChild(i).name == name) Object.DestroyImmediate(parent.GetChild(i).gameObject);
        }

        static GameObject Child(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        static Texture2D Tex(string rel) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Art/" + rel);
        static Sprite Shape(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{Root}/Art/shapes/{name}.png");
        static Sprite Icon(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"{Root}/Art/icons/{name}.png");
        static AudioClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/{name}.wav");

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

        /// <summary>Markers and the beam draw on top of buildings so they are never hidden inside one.</summary>
        static Material Overlay(Material m)
        {
            if (m.HasProperty("_ZTest")) m.SetFloat("_ZTest", (float)CompareFunction.Always);
            m.renderQueue = 3100;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Drawn in the scene like any object: hidden by a building in front of it. After the overlays, so it covers its own ghost.</summary>
        static Material InScene(Material m)
        {
            if (m.HasProperty("_ZTest")) m.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            m.renderQueue = 3101;
            EditorUtility.SetDirty(m);
            return m;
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

        static GameObject Billboard(Transform parent, string name, Material mat, float size, Vector3 localPos)
        {
            var q = Quad(parent, name, mat, size);
            q.transform.localPosition = localPos;
            q.AddComponent<FaceViewer>();
            return q;
        }

        /// <summary>A world-space canvas measured in millimetres, turned to face a seated user.</summary>
        static RectTransform Panel(Transform group, string name, float wMm, float hMm, Vector3 posM, string fill, string stroke, float sliceScale)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(group, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
            go.AddComponent<GraphicRaycaster>();

            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(wMm, hMm);
            rt.localScale = Vector3.one * 0.001f;
            rt.localPosition = posM;
            // uGUI is read from its -Z side, so +Z points away from the viewer.
            rt.localRotation = Quaternion.LookRotation(posM - ReferenceEye, Vector3.up);

            var bg = Img(rt, "Background", Shape(fill), PanelBg, 0, 0, wMm, hMm, true, sliceScale);
            bg.raycastTarget = true;
            var st = Img(rt, "Outline", Shape(stroke), PanelStroke, 0, 0, wMm, hMm, true, sliceScale);
            st.raycastTarget = false;
            return rt;
        }

        /// <summary>Child rect placed by its top-left corner, in millimetres from the parent's top-left.</summary>
        static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static Image Img(RectTransform parent, string name, Sprite sprite, Color color, float x, float y, float w, float h, bool sliced, float sliceScale)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            if (sliced)
            {
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = sliceScale;
            }
            else img.preserveAspect = true;
            return img;
        }

        static TextMeshProUGUI Txt(RectTransform parent, string name, string text, float size, Color color,
            float x, float y, float w, float h, TextAlignmentOptions align, FontStyles style)
        {
            var rt = Rect(parent, name, x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static ColorBlock Tints()
        {
            var c = ColorBlock.defaultColorBlock;
            c.normalColor = Color.white;
            c.highlightedColor = new Color(0.82f, 0.95f, 1f, 1f);
            c.pressedColor = new Color(0.55f, 0.8f, 0.9f, 1f);
            c.selectedColor = Color.white;
            c.disabledColor = new Color(0.48f, 0.54f, 0.61f, 0.6f);
            c.fadeDuration = 0.08f;
            return c;
        }

        /// <summary>A control surface: opaque fill with a thin outline, rounded to its height.</summary>
        static Image Control(RectTransform parent, string name, float x, float y, float w, float h, Color fill, Color? stroke)
        {
            float slice = 64f / Mathf.Min(w, h);
            var bg = Img(parent, name, Shape("pill-fill"), fill, x, y, w, h, true, slice);
            if (stroke.HasValue)
            {
                var edge = Img(bg.rectTransform, "Edge", Shape("pill-stroke"), stroke.Value, 0, 0, w, h, true, slice);
                edge.raycastTarget = false;
            }
            return bg;
        }

        static Button AsButton(Image bg)
        {
            var button = bg.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = Tints();
            return button;
        }

        /// <summary>Round button with a single icon.</summary>
        static Button IconButton(RectTransform parent, string name, string icon, float x, float y, float size)
        {
            var bg = Control(parent, name, x, y, size, size, PanelBgDense, ControlStroke);
            float glyph = Mathf.Min(24f, size * 0.5f), inset = (size - glyph) * 0.5f;
            var ic = Img(bg.rectTransform, "Icon", Icon(icon), TextPrimary, inset, inset, glyph, glyph, false, 1f);
            ic.raycastTarget = false;
            return AsButton(bg);
        }

        /// <summary>Button that says what it does in words, for example "–1 min".</summary>
        static Button LabelButton(RectTransform parent, string name, string label, float x, float y, float w, float h)
        {
            var bg = Control(parent, name, x, y, w, h, PanelBgDense, ControlStroke);
            Txt(bg.rectTransform, "Label", label, FBody, TextPrimary, 0, 0, w, h, TextAlignmentOptions.Center, FontStyles.Normal);
            return AsButton(bg);
        }

        /// <summary>Round button with an icon above a short label, for example a chevron over "+1 day".</summary>
        static Button StackButton(RectTransform parent, string name, string icon, string label, float x, float y, float size)
        {
            var bg = Control(parent, name, x, y, size, size, PanelBgDense, ControlStroke);
            var ic = Img(bg.rectTransform, "Icon", Icon(icon), TextPrimary, (size - 16f) * 0.5f, 9, 16, 16, false, 1f);
            ic.raycastTarget = false;
            Txt(bg.rectTransform, "Label", label, FCaption, TextPrimary, 0, 27, size, 18, TextAlignmentOptions.Center, FontStyles.Normal);
            return AsButton(bg);
        }

        /// <summary>48 mm tall pill button with an icon and a label. The primary one is solid cyan with dark text.</summary>
        static Button PillButton(RectTransform parent, string name, string label, string icon, float x, float y, float w, bool primary)
        {
            var bg = Control(parent, name, x, y, w, Ctl, primary ? Accent : PanelBgDense, primary ? (Color?)null : ControlStroke);
            Color ink = primary ? new Color(PanelBg.r, PanelBg.g, PanelBg.b, 1f) : TextPrimary;
            var ic = Img(bg.rectTransform, "Icon", Icon(icon), ink, 14, (Ctl - 22f) * 0.5f, 22, 22, false, 1f);
            ic.raycastTarget = false;
            Txt(bg.rectTransform, "Label", label, FBody, ink, 44, 0, w - 52, Ctl, TextAlignmentOptions.Left, primary ? FontStyles.Bold : FontStyles.Normal);
            return AsButton(bg);
        }

        /// <summary>Nine-slice borders from ui-kit/ui-tokens.json (left, bottom, right, top).</summary>
        static void ImportBorders()
        {
            var borders = new Dictionary<string, Vector4>
            {
                { "panel-fill-r32", new Vector4(33, 33, 33, 33) }, { "panel-stroke-r32", new Vector4(33, 33, 33, 33) },
                { "panel-fill-r16", new Vector4(17, 17, 17, 17) }, { "panel-stroke-r16", new Vector4(17, 17, 17, 17) },
                { "pill-fill", new Vector4(32, 31, 32, 31) }, { "pill-stroke", new Vector4(32, 31, 32, 31) },
                { "slider-track", new Vector4(8, 7, 8, 7) }, { "tick", new Vector4(3, 4, 3, 4) },
            };
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Art/icons", Root + "/Art/shapes" }))
            {
                var imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                if (imp == null || (imp.textureType == TextureImporterType.Sprite && imp.spriteImportMode == SpriteImportMode.Single)) continue;
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.SaveAndReimport();
            }
            foreach (var kv in borders)
            {
                var imp = AssetImporter.GetAtPath($"{Root}/Art/shapes/{kv.Key}.png") as TextureImporter;
                if (imp == null || imp.spriteBorder == kv.Value) continue;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = kv.Value;
                imp.SaveAndReimport();
            }
        }
    }
}
