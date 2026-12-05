using System.IO;
using DiceMania.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace DiceMania.EditorTools
{
    /// <summary>
    /// Creates the game's UI as an authored prefab: <c>Assets/_Game/Resources/UI/GameCanvas.prefab</c> - a Canvas that
    /// scales with the screen (1280x720 reference) with one panel per screen (Panel_HUD, Panel_Menu, Panel_LevelUp,
    /// Panel_Forge, Panel_Pause, Panel_End, ...), plus the UI sprites in <c>Assets/_Game/Art/UI</c>.
    /// Runs once; after that the prefab is yours to edit (only "Rebuild" overwrites it). Nothing is built at runtime:
    /// GameUI instantiates this prefab and fills in text, colours and fill amounts through <see cref="UiRefs"/>.
    /// </summary>
    public static class UiPrefabBuilder
    {
        public const string PrefabPath = "Assets/_Game/Resources/UI/GameCanvas.prefab";
        const string SpriteDir = "Assets/_Game/Art/UI";

        static readonly Color Panel = new Color(0.06f, 0.07f, 0.14f, 0.92f);
        static readonly Color PanelLight = new Color(0.12f, 0.14f, 0.26f, 0.95f);
        static readonly Color Slate = new Color(0.37f, 0.44f, 0.7f, 1f);
        static readonly Color DarkText = new Color(0.06f, 0.07f, 0.13f);
        static readonly Color Muted = new Color(0.25f, 0.27f, 0.4f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.25f);

        const string TutorialText = "WASD move  -  SPACE (or click the die) rolls  -  Q / E / R (1 / 2 / 3), a click or a tap on a button uses an ability  -  ESC pause";

        static Font font;
        static Sprite white, glass, ring, disc, ringThin, rim, vignette, burst;

        [MenuItem("Dice Mania/Setup/Create UI Prefab", priority = 60)]
        public static void CreateMenu() => Create(false);

        [MenuItem("Dice Mania/Setup/Add Missing UI to Prefab (keeps your edits)", priority = 61)]
        public static void AddMissingMenu() => AddMissing();

        [MenuItem("Dice Mania/Setup/Rebuild UI Prefab (overwrites your edits)", priority = 62)]
        public static void RebuildMenu()
        {
            if (EditorUtility.DisplayDialog("Rebuild UI prefab", "Overwrite " + PrefabPath + " (and lose any edits made to it)?", "Rebuild", "Cancel"))
                Create(true);
        }

        /// <summary>CLI: -executeMethod DiceMania.EditorTools.UiPrefabBuilder.CreateBatch</summary>
        public static void CreateBatch()
        {
            bool force = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-force") >= 0;
            Create(force);
            EditorApplication.Exit(0);
        }

        public static void Create(bool force)
        {
            if (!force && File.Exists(PrefabPath)) { AddMissing(); return; }
            MakeSprites();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = BuildCanvas();
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[DiceMania UI] Created " + PrefabPath);
        }

        /// <summary>
        /// Adds UI that newer versions of the game need (e.g. the ability bar) to the existing prefab, without touching
        /// anything already in it - your layout and style edits stay.
        /// </summary>
        public static void AddMissing()
        {
            if (!File.Exists(PrefabPath)) { Create(false); return; }
            LoadSprites();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var ui = root.GetComponent<UiRefs>();
                var added = new System.Collections.Generic.List<string>();
                if (ui != null && ui.Hud != null && (ui.AbilityBar == null || ui.AbilitySlots == null || ui.AbilitySlots.Length == 0))
                {
                    BuildAbilityBar(ui.Hud.transform, ui);
                    // The tutorial line moves above the bar (only if it is still where the builder put it).
                    if (ui.TutorialHint != null && Mathf.Abs(ui.TutorialHint.rectTransform.anchoredPosition.y - 126f) < 0.5f)
                        ui.TutorialHint.rectTransform.anchoredPosition = new Vector2(ui.TutorialHint.rectTransform.anchoredPosition.x, 170f);
                    added.Add("Panel_HUD/BottomCenter (ability bar)");
                }
                if (ui != null && ui.Hud != null && ui.BossPowerBar == null)
                {
                    BuildBossBar(ui.Hud.transform, ui);
                    added.Add("Panel_HUD/BossPowers (boss power slots Z / X / C)");
                }
                if (ui != null && ui.AbilitySlots != null && ui.AbilitySlots.Length > 0 && ui.AbilitySlots[0].NameOutline == null)
                {
                    foreach (var sl in ui.AbilitySlots) sl.NameOutline = NameOutline(sl.Name);
                    added.Add("ability button name outlines");
                }
                if (ui != null && ui.Menu != null && ui.PageHome != null && ui.PageDev == null)
                {
                    var backs = new System.Collections.Generic.List<ButtonUi>(ui.BackButtons ?? new ButtonUi[0]);
                    BuildDevPage(ui.Menu.transform, ui.PageHome.transform, ui, backs);
                    ui.BackButtons = backs.ToArray();
                    added.Add("Panel_Menu/Page_Dev (Dev Mode) + its button on Page_Home");
                }
                // The tutorial line names the new controls (only if it still has the builder's old text).
                const string oldTutorial = "WASD move  -  SPACE (or click the die) rolls  -  click / tap uses the rolled ability  -  ESC pause";
                if (ui != null && ui.TutorialHint != null && ui.TutorialHint.text == oldTutorial)
                {
                    ui.TutorialHint.text = TutorialText;
                    added.Add("tutorial line text (ability keys)");
                }
                // Hand-drawn art style: the campus map needs its OpenStreetMap credit on the main menu.
                if (ui != null && ui.Menu != null && ui.Menu.transform.Find("MapCredit") == null)
                {
                    var credit = Txt(BL(ui.Menu.transform, "MapCredit", 20, 34, 760, 22),
                        "Campus: Rajshahi University. " + DiceMania.Presentation.CampusView.Credit, 13, TextAnchor.MiddleLeft,
                        new Color(1f, 0.98f, 0.92f), FontStyle.Normal, false);
                    var ol = credit.gameObject.AddComponent<Outline>();
                    ol.effectColor = new Color(0.12f, 0.09f, 0.08f, 0.85f);
                    ol.effectDistance = new Vector2(1.2f, -1.2f);
                    added.Add("Panel_Menu/MapCredit (OpenStreetMap credit)");
                }
                // White HUD text on the light paper ground: give every shadowed label a thin ink outline as well.
                int inked = 0;
                foreach (var sh in root.GetComponentsInChildren<Shadow>(true))
                {
                    if (sh is Outline || sh.GetComponent<Text>() == null || sh.GetComponent<Outline>() != null) continue;
                    var ol = sh.gameObject.AddComponent<Outline>();
                    ol.effectColor = new Color(0.12f, 0.09f, 0.08f, 0.8f);
                    ol.effectDistance = new Vector2(1.2f, -1.2f);
                    ol.enabled = sh.enabled;
                    inked++;
                }
                if (inked > 0) added.Add($"ink outlines on {inked} text label(s)");
                // Codex pages (heroes, enemies & bosses, abilities) and their buttons, plus the Tutorial button.
                if (ui != null && (AddCodexClip(ui.CodexHeroes) | AddCodexClip(ui.CodexBestiary) | AddCodexClip(ui.CodexAbilities)))
                    added.Add("codex 'in action' clips (and the detail layout moved aside for them)");
                if (ui != null && ui.Menu != null && ui.PageHome != null && (ui.CodexHeroes == null || ui.CodexHeroes.Root == null))
                {
                    var backs = new System.Collections.Generic.List<ButtonUi>(ui.BackButtons ?? new ButtonUi[0]);
                    BuildCodex(ui.Menu.transform, ui.PageHome.transform, ui, backs);
                    ui.BackButtons = backs.ToArray();
                    added.Add("Panel_Menu/Page_Heroes, Page_Bestiary, Page_Abilities + their buttons and the Tutorial button on Page_Home");
                }
                // The guided tutorial's card.
                if (ui != null && (ui.Tutorial == null || ui.Tutorial.Root == null))
                {
                    BuildTutorial(root.transform, ui);
                    var banner = root.transform.Find("Panel_Banner");
                    if (banner != null) ui.Tutorial.Root.transform.SetSiblingIndex(banner.GetSiblingIndex());
                    added.Add("Panel_Tutorial (guided tutorial card)");
                }
                if (ui != null) IsolateDynamicPanels(ui, added);
                if (added.Count > 0)
                {
                    EditorUtility.SetDirty(ui);
                    PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    AssetDatabase.SaveAssets();
                    Debug.Log("[DiceMania UI] Added to " + PrefabPath + ": " + string.Join(", ", added));
                }
                else Debug.Log("[DiceMania UI] " + PrefabPath + " is up to date (use Rebuild to overwrite it).");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        /// <summary>The sprites made by an earlier Create (made again only if they are missing).</summary>
        static void LoadSprites()
        {
            Sprite L(string n) => AssetDatabase.LoadAssetAtPath<Sprite>(SpriteDir + "/" + n + ".png");
            white = L("UI_White"); glass = L("UI_Glass"); ring = L("UI_Ring"); disc = L("UI_Disc");
            ringThin = L("UI_RingThin"); rim = L("UI_Rim"); vignette = L("UI_Vignette"); burst = L("UI_BurstLines");
            if (white == null || glass == null || ring == null || disc == null || ringThin == null || rim == null) MakeSprites();
        }

        // ================================================================== sprites

        static void MakeSprites()
        {
            Directory.CreateDirectory(SpriteDir);
            white = SaveSprite("UI_White", Tex(8, (x, y) => Color.white));
            glass = SaveSprite("UI_Glass", Tex(256, GlassPixel));
            ring = SaveSprite("UI_Ring", Tex(128, (dx, dy) => RingPixel(dx, dy, 0.76f, 0.97f, 0.4f, 128)));
            disc = SaveSprite("UI_Disc", Tex(128, (dx, dy) => RingPixel(dx, dy, 0f, 0.97f, 1f, 128)));
            ringThin = SaveSprite("UI_RingThin", Tex(256, (dx, dy) => RingPixel(dx, dy, 0.877f, 0.995f, 0f, 256)));
            rim = SaveSprite("UI_Rim", Tex(512, (dx, dy) => RingPixel(dx, dy, 0.947f, 0.998f, 0f, 512)));
            vignette = SaveSprite("UI_Vignette", Tex(128, (dx, dy) =>
            {
                float r = Mathf.Sqrt(dx * dx + dy * dy) / 1.2f;
                return new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1f, r)));
            }));
            burst = SaveSprite("UI_BurstLines", BurstTex(256));
        }

        delegate Color PixelFn(float dx, float dy);

        /// <summary>A square texture; the function gets coordinates in -1..1 (y up).</summary>
        static Texture2D Tex(int size, PixelFn fn)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = fn((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        static Color RingPixel(float dx, float dy, float inner, float outer, float middleAlpha, int size)
        {
            float r = Mathf.Sqrt(dx * dx + dy * dy), px1 = 2f / size;
            float band = Mathf.Clamp01((r - inner) / px1 + 0.5f) * Mathf.Clamp01((outer - r) / px1 + 0.5f);
            float mid = r < inner ? middleAlpha * 0.35f : 0f;
            return band > 0f ? new Color(1f, 1f, 1f, Mathf.Max(band, mid)) : new Color(0f, 0f, 0f, mid);
        }

        /// <summary>The original's glassy circle: faint tinted body, bright rim, soft highlight at the top left.</summary>
        static Color GlassPixel(float dx, float dy)
        {
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float aa = Mathf.Clamp01((1f - r) * 128f);
            if (aa <= 0f) return new Color(0f, 0f, 0f, 0f);
            float rimV = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 0.985f, r)) * (1f - Mathf.InverseLerp(0.985f, 1f, r) * 0.3f);
            float hx = dx + 0.32f, hy = dy - 0.42f;
            float highlight = Mathf.Clamp01(1f - Mathf.Sqrt(hx * hx + hy * hy) * 1.7f) * 0.2f;
            float body = 0.1f + 0.08f * Mathf.Clamp01(0.5f + dy * 0.5f);
            float a = Mathf.Clamp01(body + rimV * 0.55f + highlight) * aa;
            Color c = Color.Lerp(new Color(0.62f, 0.68f, 0.85f), Color.white, Mathf.Clamp01(rimV + highlight * 2f));
            return new Color(c.r, c.g, c.b, a);
        }

        /// <summary>Anime burst lines: random wedges radiating from a clear centre.</summary>
        static Texture2D BurstTex(int size)
        {
            const int rays = 56;
            var rnd = new System.Random(3);
            var width = new float[rays];
            var start = new float[rays];
            for (int i = 0; i < rays; i++) { width[i] = 0.15f + (float)rnd.NextDouble() * 0.45f; start[i] = 0.42f + (float)rnd.NextDouble() * 0.3f; }
            return Tex(size, (dx, dy) =>
            {
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a01 = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) % 1f;
                float f = a01 * rays;
                int i = (int)f % rays;
                float within = f - Mathf.Floor(f);
                float w = width[i] * Mathf.InverseLerp(start[i], 1.3f, r);
                float a = (within < w ? 1f : 0f) * Mathf.InverseLerp(start[i], start[i] + 0.12f, r);
                return new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            });
        }

        static Sprite SaveSprite(string name, Texture2D tex)
        {
            string path = SpriteDir + "/" + name + ".png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        // ================================================================== building blocks

        static RectTransform Node(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform)) { layer = 5 };
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static RectTransform Stretch(Transform parent, string name)
        {
            var rt = Node(parent, name, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        // Placement in the reference 1280x720 layout. TL/TR/BL/BR: offsets of the element's corner from that screen
        // corner (y measured down from the top for T*, up from the bottom for B*). C: centre offset from the screen centre.
        static readonly Vector2 TLa = new Vector2(0, 1), TRa = new Vector2(1, 1), BLa = new Vector2(0, 0), BRa = new Vector2(1, 0), Ca = new Vector2(0.5f, 0.5f), TCa = new Vector2(0.5f, 1), BCa = new Vector2(0.5f, 0);

        static RectTransform TL(Transform p, string n, float x, float y, float w, float h) => Node(p, n, TLa, TLa, new Vector2(x, -y), new Vector2(w, h));
        static RectTransform TR(Transform p, string n, float right, float y, float w, float h) => Node(p, n, TRa, TRa, new Vector2(-right, -y), new Vector2(w, h));
        static RectTransform BL(Transform p, string n, float x, float y, float w, float h) => Node(p, n, BLa, BLa, new Vector2(x, y), new Vector2(w, h));
        static RectTransform BR(Transform p, string n, float right, float y, float w, float h) => Node(p, n, BRa, BRa, new Vector2(-right, y), new Vector2(w, h));
        static RectTransform C(Transform p, string n, float cx, float cy, float w, float h) => Node(p, n, Ca, Ca, new Vector2(cx, cy), new Vector2(w, h));
        static RectTransform TC(Transform p, string n, float y, float w, float h) => Node(p, n, TCa, TCa, new Vector2(0, -y), new Vector2(w, h));
        /// <summary>Centred on a point given relative to an anchor corner (circles in the HUD corners).</summary>
        static RectTransform At(Transform p, string n, Vector2 anchor, float x, float y, float w, float h) => Node(p, n, anchor, Ca, new Vector2(x, y), new Vector2(w, h));

        static Image Img(RectTransform rt, Color color, Sprite sprite = null, bool raycast = false)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : white;
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        static Image Filled(RectTransform rt, Color color, Image.FillMethod method, Sprite sprite = null)
        {
            var img = Img(rt, color, sprite);
            img.type = Image.Type.Filled;
            img.fillMethod = method;
            img.fillAmount = 1f;
            if (method == Image.FillMethod.Horizontal) img.fillOrigin = (int)Image.OriginHorizontal.Left;
            if (method == Image.FillMethod.Radial360) { img.fillOrigin = (int)Image.Origin360.Top; img.fillClockwise = true; }
            return img;
        }

        static Text Txt(RectTransform rt, string text, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal, bool shadow = true)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = text;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.fontStyle = style;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            if (shadow)
            {
                var s = rt.gameObject.AddComponent<Shadow>();
                s.effectColor = new Color(0f, 0f, 0f, 0.7f);
                s.effectDistance = new Vector2(2f, -2f);
            }
            return t;
        }

        static Text Label(Transform p, string n, float x, float y, float w, float h, string text, int size, TextAnchor align, Color color,
            FontStyle style = FontStyle.Normal) => Txt(TL(p, n, x, y, w, h), text, size, align, color, style);

        static ButtonUi Btn(RectTransform rt, string label, int size, Color bg, Color textColor)
        {
            var img = Img(rt, bg, null, true);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var colors = b.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.6f, 0.6f);
            b.colors = colors;
            var l = Txt(Stretch(rt, "Label"), label, size, TextAnchor.MiddleCenter, textColor, FontStyle.Bold, false);
            return new ButtonUi { Button = b, Background = img, Label = l };
        }

        static GameObject PanelRoot(Transform parent, string name) => Stretch(parent, name).gameObject;

        // ================================================================== the canvas

        static GameObject BuildCanvas()
        {
            var go = new GameObject("GameCanvas", typeof(RectTransform)) { layer = 5 };
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f; // same size on every aspect ratio, like the old 1280x720 virtual canvas
            go.AddComponent<GraphicRaycaster>();
            var ui = go.AddComponent<UiRefs>();
            var t = go.transform;

            BuildScreenFx(t, ui);
            BuildFloaters(t, ui);
            BuildHud(t, ui);
            BuildMenu(t, ui);
            BuildLevelUp(t, ui);
            BuildForge(t, ui);
            BuildPause(t, ui);
            BuildEnd(t, ui);
            BuildTutorial(t, ui);
            var banner = PanelRoot(t, "Panel_Banner").transform;
            ui.Banner = Txt(TC(banner, "Banner", 150, 1280, 50), "", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            IsolateDynamicPanels(ui, null);

            var es = new GameObject("EventSystem", typeof(EventSystem));
            es.transform.SetParent(t, false);
            var module = es.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            return go;
        }

        /// <summary>
        /// Performance: the panels that change every frame (damage numbers flying around, the screen flash / burst lines,
        /// the HUD bars and cooldowns) get their own nested Canvas. uGUI rebuilds a canvas's whole batch when anything in it
        /// moves or changes, so with one big canvas every damage number re-meshed the entire UI each frame (several ms in
        /// hordes). Nested canvases rebuild alone. Pure-visual panels also stop catching clicks.
        /// </summary>
        static void IsolateDynamicPanels(UiRefs ui, System.Collections.Generic.List<string> added)
        {
            var root = ui.transform;
            var fx = root.Find("Panel_ScreenFx");
            if (Isolate(ui.FloaterLayer != null ? ui.FloaterLayer.gameObject : null, false)) added?.Add("own Canvas on Panel_Floaters");
            if (Isolate(fx != null ? fx.gameObject : null, false)) added?.Add("own Canvas on Panel_ScreenFx");
            if (Isolate(ui.Hud, true)) added?.Add("own Canvas on Panel_HUD");
            if (ui.Tutorial != null && Isolate(ui.Tutorial.Root, true)) added?.Add("own Canvas on Panel_Tutorial");
            int quiet = 0;
            foreach (var g in new[] { ui.FloaterLayer != null ? ui.FloaterLayer.gameObject : null, fx != null ? fx.gameObject : null })
                if (g != null)
                    foreach (var gr in g.GetComponentsInChildren<Graphic>(true))
                        if (gr.raycastTarget) { gr.raycastTarget = false; quiet++; }
            if (quiet > 0) added?.Add($"raycasts off on {quiet} effect graphic(s)");
        }

        static bool Isolate(GameObject go, bool raycast)
        {
            if (go == null || go.GetComponent<Canvas>() != null) return false;
            go.AddComponent<Canvas>();
            if (raycast && go.GetComponent<GraphicRaycaster>() == null) go.AddComponent<GraphicRaycaster>();
            return true;
        }

        static void BuildScreenFx(Transform t, UiRefs ui)
        {
            var p = PanelRoot(t, "Panel_ScreenFx").transform;
            ui.Vignette = Img(Stretch(p, "HurtVignette"), new Color(1f, 0.08f, 0.12f, 0f), vignette);
            ui.BurstLines = Img(C(p, "BurstLines", 0, 0, 1920, 1920), new Color(1f, 1f, 1f, 0f), burst);
            ui.Flash = Img(Stretch(p, "WhiteFlash"), new Color(1f, 1f, 1f, 0f));
        }

        static void BuildFloaters(Transform t, UiRefs ui)
        {
            var p = Stretch(t, "Panel_Floaters");
            ui.FloaterLayer = p;
            ui.Floaters = new Text[64];
            for (int i = 0; i < ui.Floaters.Length; i++)
            {
                var f = Txt(C(p, "Floater_" + i.ToString("00"), 0, 0, 200, 40), "", 15, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
                f.horizontalOverflow = HorizontalWrapMode.Overflow;
                f.gameObject.SetActive(false);
                ui.Floaters[i] = f;
            }
        }

        static void BuildHud(Transform t, UiRefs ui)
        {
            var hud = PanelRoot(t, "Panel_HUD");
            ui.Hud = hud;
            var h = hud.transform;

            // ---- Top left: "+" and HP bar (white, red ghost), XP, level, weapon / passive icons ----
            var tl = TL(h, "TopLeft", 0, 0, 520, 100);
            ui.Cross = new[]
            {
                Img(TL(tl, "Cross_V", 25.6f, 13, 10.8f, 30), Color.white),
                Img(TL(tl, "Cross_H", 16, 22.6f, 30, 10.8f), Color.white),
            };
            Img(TL(tl, "HpBack", 58, 21, 370, 15), new Color(1f, 1f, 1f, 0.13f));
            ui.HpGhost = Filled(TL(tl, "HpGhost", 58, 21, 370, 15), new Color(1f, 0.32f, 0.32f, 0.9f), Image.FillMethod.Horizontal);
            ui.HpFill = Filled(TL(tl, "HpFill", 58, 21, 370, 15), Color.white, Image.FillMethod.Horizontal);
            ui.HpText = Label(tl, "HpText", 436, 16, 120, 24, "100/100", 13, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.75f));
            Img(TL(tl, "XpBack", 58, 40, 370, 4), new Color(1f, 1f, 1f, 0.08f));
            ui.XpFill = Filled(TL(tl, "XpFill", 58, 40, 370, 4), new Color(0.35f, 0.65f, 1f), Image.FillMethod.Horizontal);
            ui.LevelText = Label(tl, "LevelText", 58, 46, 60, 20, "LV 1", 11, TextAnchor.MiddleLeft, new Color(0.6f, 0.8f, 1f));
            ui.WeaponIcons = new Image[8];
            ui.WeaponLevels = new Text[8];
            for (int i = 0; i < 8; i++)
            {
                var r = TL(tl, "Weapon_" + i, 100 + i * 25, 47, 22, 22);
                ui.WeaponIcons[i] = Img(r, Color.white);
                ui.WeaponLevels[i] = Txt(Stretch(r, "Level"), "1", 11, TextAnchor.MiddleCenter, Color.black, FontStyle.Normal, false);
            }
            ui.PassiveIcons = new Image[8];
            ui.PassiveLevels = new Text[8];
            for (int i = 0; i < 8; i++)
            {
                var r = TL(tl, "Passive_" + i, 310 + i * 19, 50, 16, 16);
                ui.PassiveIcons[i] = Img(r, new Color(0.5f, 0.7f, 1f, 0.7f));
                ui.PassiveLevels[i] = Txt(Stretch(r, "Level"), "1", 11, TextAnchor.MiddleCenter, Color.black, FontStyle.Normal, false);
            }
            ui.RelicsText = Label(tl, "RelicsText", 100, 70, 300, 20, "", 11, TextAnchor.MiddleLeft, new Color(1f, 0.8f, 0.4f));

            // ---- Top centre: "Wave: 01", countdown, boss bar ----
            var tc = TC(h, "TopCenter", 0, 640, 100);
            ui.WaveText = Txt(TC(tc, "WaveText", 12, 640, 36), "Wave: 01", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.TimerText = Txt(TC(tc, "TimerText", 50, 640, 30), "60s", 24, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.BossName = Txt(TC(tc, "BossName", 48, 640, 24), "", 16, TextAnchor.MiddleCenter, new Color(1f, 0.5f, 0.75f));
            var bossBar = TC(tc, "BossBar", 74, 500, 12);
            Img(bossBar, new Color(0.15f, 0.02f, 0.1f, 0.85f));
            ui.BossFill = Filled(Stretch(bossBar, "Fill"), new Color(1f, 0.25f, 0.6f), Image.FillMethod.Horizontal);
            ui.BossBar = bossBar.gameObject;

            // ---- Top right: score, gold, kills ----
            var tr = TR(h, "TopRight", 0, 0, 340, 100);
            ui.ScoreText = Txt(TR(tr, "ScoreText", 20, 16, 300, 34), "Score: 0", 25, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);
            ui.GoldText = Txt(TR(tr, "GoldText", 20, 50, 300, 22), "Gold: 0", 15, TextAnchor.MiddleRight, Gold);
            ui.KillsText = Txt(TR(tr, "KillsText", 20, 70, 300, 22), "Kills: 0", 15, TextAnchor.MiddleRight, new Color(1, 1, 1, 0.6f));

            // ---- Bottom left: glass quarter circle with the rolls left, like the original ----
            var bl = BL(h, "BottomLeft", 0, 0, 440, 140);
            Img(At(bl, "Glass", BLa, -8, -8, 264, 264), Color.white, glass);
            ui.RechargeRing = Filled(At(bl, "RechargeRing", BLa, -8, -8, 264, 264), new Color(0.72f, 0.5f, 1f, 0.9f), Image.FillMethod.Radial360, rim);
            ui.RollsPop = At(bl, "RollsPop", BLa, 51, 55, 90, 90);
            ui.RollsText = Txt(Stretch(ui.RollsPop, "RollsText"), "5", 52, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            Txt(BL(bl, "RollsLabel", 126, 10, 300, 22), "Dice Rolls remaining.", 13, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.9f));

            // ---- Bottom right: the die in a glass circle, its six face rings, the ability + cooldown ring ----
            var br = BR(h, "BottomRight", 0, 0, 460, 340);
            Img(At(br, "Glass", BRa, 8, -8, 284, 284), Color.white, glass);
            ui.FaceRings = new Image[6];
            ui.FaceDiscs = new Image[6];
            ui.FaceNumbers = new Text[6];
            for (int s = 0; s < 6; s++)
            {
                float a = (171f - s * 14.8f) * Mathf.Deg2Rad;
                var r = At(br, "Face_" + (s + 1), BRa, 8 + Mathf.Cos(a) * 187f, -8 + Mathf.Sin(a) * 187f, 28, 28);
                ui.FaceDiscs[s] = Img(Stretch(r, "Disc"), Color.white, disc);
                ui.FaceRings[s] = Img(Stretch(r, "Ring"), Color.white, ring);
                ui.FaceNumbers[s] = Txt(Stretch(r, "Number"), (s + 1).ToString(), 14, TextAnchor.MiddleCenter, Color.black, FontStyle.Bold, false);
            }
            ui.ExtraDice = new RawImage[2];
            for (int i = 0; i < 2; i++)
            {
                var r = At(br, "ExtraDie_" + (i + 2), BRa, -236 - i * 84, 50, 92, 92);
                ui.ExtraDice[i] = r.gameObject.AddComponent<RawImage>();
                ui.ExtraDice[i].raycastTarget = false;
            }
            var dieR = At(br, "Die", BRa, -66, 64, 112, 112);
            ui.DieImage = dieR.gameObject.AddComponent<RawImage>();
            ui.DieImage.raycastTarget = false;
            Img(At(br, "CooldownBack", BRa, -66, 64, 114, 114), new Color(0f, 0f, 0f, 0.45f), ringThin);
            ui.CooldownFill = Filled(At(br, "CooldownRing", BRa, -66, 64, 114, 114), Color.white, Image.FillMethod.Radial360, ringThin);
            ui.CooldownText = Txt(At(br, "CooldownText", BRa, -66, 64, 100, 36), "", 28, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.AbilityName = Txt(BR(br, "AbilityName", 20, 218, 420, 30), "", 24, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);
            ui.AbilityHint = Txt(BR(br, "AbilityHint", 20, 198, 420, 22), "", 15, TextAnchor.MiddleRight, new Color(1, 1, 1, 0.72f));
            ui.RollPrompt = Txt(BR(br, "RollPrompt", 20, 210, 420, 26), "ROLL!  [SPACE] or click the die", 16, TextAnchor.MiddleRight, new Color(1, 1, 1, 0.85f));
            ui.ComboText = Txt(BR(br, "ComboText", 20, 250, 420, 26), "", 16, TextAnchor.MiddleRight, new Color(1f, 0.85f, 0.25f));
            ui.StatusMorph = Txt(BR(br, "StatusMorph", 20, 282, 400, 22), "", 15, TextAnchor.MiddleRight, Color.white);
            var mb = BR(br, "MorphBar", 20, 276, 240, 6);
            Img(mb, new Color(0f, 0f, 0f, 0.6f));
            ui.MorphFill = Filled(Stretch(mb, "Fill"), Color.white, Image.FillMethod.Horizontal);
            ui.MorphBar = mb.gameObject;
            ui.StatusAegis = Txt(BR(br, "StatusAegis", 20, 316, 400, 22), "", 15, TextAnchor.MiddleRight, new Color(1f, 0.85f, 0.4f));
            ui.StatusGoldRush = Txt(BR(br, "StatusGoldRush", 20, 338, 400, 22), "", 15, TextAnchor.MiddleRight, new Color(1f, 0.8f, 0f));

            // ---- Centre: tutorial line, Morph target label, touch joystick ----
            BuildAbilityBar(h, ui);
            BuildBossBar(h, ui);
            ui.TutorialHint = Txt(Node(h, "TutorialHint", BCa, BCa, new Vector2(0, 170), new Vector2(1200, 24)),
                TutorialText, 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.85f));
            var mh = Node(h, "MorphHint", BLa, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(320, 22));
            ui.MorphHint = Txt(mh, "", 13, TextAnchor.MiddleLeft, new Color(1f, 0.5f, 0.75f));
            ui.MorphHint.horizontalOverflow = HorizontalWrapMode.Overflow;
            ui.JoystickBase = Img(Node(h, "JoystickBase", BLa, Ca, Vector2.zero, new Vector2(160, 160)), Color.white, glass);
            ui.JoystickKnob = Img(Node(h, "JoystickKnob", BLa, Ca, Vector2.zero, new Vector2(66, 66)), new Color(1f, 1f, 1f, 0.35f), disc);
        }

        /// <summary>
        /// Bottom centre: one round button per die (up to 3) with the rolled ability, its cooldown ring, key badge
        /// (Q / E / R) and level / uses. The game centres the visible buttons using the spacing between Ability_1 and Ability_2.
        /// </summary>
        static void BuildAbilityBar(Transform hud, UiRefs ui)
        {
            var bar = Node(hud, "BottomCenter", BCa, BCa, Vector2.zero, new Vector2(420, 150));
            ui.AbilityBar = bar;
            ui.AbilitySlots = new AbilitySlotUi[3];
            string[] keys = { "Q", "E", "R" };
            for (int i = 0; i < 3; i++)
            {
                var r = Node(bar, "Ability_" + (i + 1), BCa, Ca, new Vector2((i - 1) * 112f, 62f), new Vector2(96, 96));
                var slot = new AbilitySlotUi { Root = r };
                slot.Background = Img(r, Color.white, glass, true);
                slot.Selected = Img(C(r, "Selected", 0, 0, 120, 120), new Color(1f, 1f, 1f, 0.95f), ringThin);
                slot.FaceDisc = Img(C(r, "FaceDisc", 0, 0, 72, 72), Color.white, disc);
                Img(C(r, "CooldownBack", 0, 0, 96, 96), new Color(0f, 0f, 0f, 0.45f), ringThin);
                slot.CooldownFill = Filled(C(r, "CooldownRing", 0, 0, 96, 96), Color.white, Image.FillMethod.Radial360, ringThin);
                slot.Name = Txt(C(r, "Name", 0, 7, 92, 22), "", 13, TextAnchor.MiddleCenter, DarkText, FontStyle.Bold, false);
                slot.NameOutline = NameOutline(slot.Name);
                slot.Info = Txt(C(r, "Info", 0, -11, 92, 18), "", 11, TextAnchor.MiddleCenter, new Color(0.06f, 0.07f, 0.13f, 0.8f), FontStyle.Normal, false);
                slot.CooldownText = Txt(C(r, "CooldownText", 0, -12, 92, 24), "", 18, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
                var badge = Node(r, "KeyBadge", TLa, Ca, new Vector2(10, -10), new Vector2(30, 30));
                Img(badge, new Color(0.06f, 0.07f, 0.14f, 0.92f), disc);
                slot.Key = Txt(Stretch(badge, "Key"), keys[i], 15, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, false);
                ui.AbilitySlots[i] = slot;
            }
            ui.AbilityBarHint = Txt(Node(bar, "Hint", BCa, BCa, new Vector2(0, 142), new Vector2(640, 22)), "", 14, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.8f));
        }

        /// <summary>Thin ink outline for a button name, off until the game draws the name light on a dark face.</summary>
        static Outline NameOutline(Text t)
        {
            if (t == null) return null;
            var ol = t.GetComponent<Outline>() ?? t.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(0.05f, 0.04f, 0.06f, 0.9f);
            ol.effectDistance = new Vector2(1.3f, -1.3f);
            ol.enabled = false;
            return ol;
        }

        /// <summary>
        /// Boss powers: a row of 3 smaller round buttons (Z / X / C) above the dice's ability bar. Beaten bosses' powers go
        /// here and stay; the dice never touch them. The game shows the row once the first boss power is won.
        /// </summary>
        static void BuildBossBar(Transform hud, UiRefs ui)
        {
            var bar = Node(hud, "BossPowers", BCa, BCa, new Vector2(0, 128), new Vector2(300, 84));
            ui.BossPowerBar = bar;
            ui.BossSlots = new AbilitySlotUi[3];
            string[] keys = { "Z", "X", "C" };
            for (int i = 0; i < 3; i++)
            {
                var r = Node(bar, "Boss_" + (i + 1), BCa, Ca, new Vector2((i - 1) * 88f, 40f), new Vector2(74, 74));
                var slot = new AbilitySlotUi { Root = r };
                slot.Background = Img(r, new Color(1f, 0.85f, 0.5f), glass, true);
                slot.Selected = Img(C(r, "Selected", 0, 0, 94, 94), new Color(1f, 1f, 1f, 0.95f), ringThin);
                slot.FaceDisc = Img(C(r, "FaceDisc", 0, 0, 56, 56), Color.white, disc);
                Img(C(r, "CooldownBack", 0, 0, 74, 74), new Color(0f, 0f, 0f, 0.45f), ringThin);
                slot.CooldownFill = Filled(C(r, "CooldownRing", 0, 0, 74, 74), Color.white, Image.FillMethod.Radial360, ringThin);
                slot.Name = Txt(C(r, "Name", 0, 5, 86, 20), "", 11, TextAnchor.MiddleCenter, DarkText, FontStyle.Bold, false);
                slot.NameOutline = NameOutline(slot.Name);
                slot.Info = Txt(C(r, "Info", 0, -10, 80, 16), "", 10, TextAnchor.MiddleCenter, new Color(0.06f, 0.07f, 0.13f, 0.8f), FontStyle.Normal, false);
                slot.CooldownText = Txt(C(r, "CooldownText", 0, -10, 80, 20), "", 15, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
                var badge = Node(r, "KeyBadge", TLa, Ca, new Vector2(8, -8), new Vector2(26, 26));
                Img(badge, new Color(0.36f, 0.12f, 0.08f, 0.95f), disc);
                slot.Key = Txt(Stretch(badge, "Key"), keys[i], 13, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold, false);
                ui.BossSlots[i] = slot;
            }
            ui.BossPowerLabel = Txt(Node(bar, "Label", BCa, BCa, new Vector2(-196, 30), new Vector2(90, 20)), "BOSS", 12,
                TextAnchor.MiddleRight, new Color(1f, 0.85f, 0.5f), FontStyle.Bold);
            bar.gameObject.SetActive(false);
        }

        /// <summary>Dev Mode: draft a run (hero, dice and their faces, wave, boss, level, weapons) to playtest quickly.</summary>
        static void BuildDevPage(Transform m, Transform home, UiRefs ui, System.Collections.Generic.List<ButtonUi> backs)
        {
            ui.DevModeButton = Btn(BR(home, "DevModeButton", 20, 24, 180, 42), "DEV MODE", 16, new Color(0.18f, 0.42f, 0.34f), Color.white);
            var dev = PanelRoot(m, "Page_Dev");
            ui.PageDev = dev;
            var d = dev.transform;
            Txt(TC(d, "Header", 160, 1280, 34), "DEV MODE", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            Txt(TC(d, "SubHeader", 188, 1280, 20), "Draft a run to playtest - click a value for the next one, SHIFT + click for the previous. Dev runs earn no chips.",
                13, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.6f), FontStyle.Normal, false);

            int rows = 10;
            ui.DevRows = new RowSlot[rows];
            for (int i = 0; i < rows; i++)
            {
                var r = Node(d, "DevRow_" + i, Ca, Ca, new Vector2(-330, 128 - i * 40), new Vector2(440, 34));
                Img(r, Panel);
                ui.DevRows[i] = new RowSlot
                {
                    Root = r.gameObject,
                    Title = Label(r, "Title", 12, 0, 170, 34, "Setting", 15, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold),
                    Action = Btn(TL(r, "ValueButton", 184, 3, 248, 28), "-", 15, Slate, DarkText),
                };
            }

            ui.DevFaces = new ButtonUi[18];
            ui.DevDieLabels = new Text[3];
            for (int k = 0; k < 3; k++)
            {
                float y = 110 - k * 90;
                ui.DevDieLabels[k] = Txt(C(d, "DieLabel_" + k, 300, y + 32, 600, 22), "Die " + (k + 1), 14, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.8f), FontStyle.Bold);
                for (int s = 0; s < 6; s++)
                    ui.DevFaces[k * 6 + s] = Btn(C(d, "DevFace_" + k + "_" + s, 300 + (s - 2.5f) * 100, y, 96, 44), (s + 1).ToString(), 13, Slate, Color.white);
            }
            ui.DevClearFaces = Btn(C(d, "DevClearFacesButton", 300, -140, 300, 36), "Use the hero's own faces", 14, Muted, Color.white);
            ui.DevHint = Txt(C(d, "DevHint", 300, -190, 600, 44), "", 13, TextAnchor.UpperCenter, new Color(1, 1, 1, 0.65f), FontStyle.Normal, false);
            ui.DevStart = Btn(C(d, "DevStartButton", 0, -282, 340, 52), "START DEV RUN", 22, new Color(0.7f, 0.25f, 0.35f), Color.white);
            ui.DevReset = Btn(BR(d, "DevResetButton", 20, 66, 170, 44), "Reset", 16, Muted, Color.white);
            Back(d, ui, backs);
        }

        static ButtonUi Back(Transform page, UiRefs ui, System.Collections.Generic.List<ButtonUi> backs)
        {
            var b = Btn(BL(page, "BackButton", 20, 66, 160, 44), "< Back", 18, Muted, Color.white);
            backs.Add(b);
            return b;
        }

        static void BuildMenu(Transform t, UiRefs ui)
        {
            var menu = PanelRoot(t, "Panel_Menu");
            ui.Menu = menu;
            var m = menu.transform;
            Img(Stretch(m, "Dim"), new Color(0f, 0f, 0.02f, 0.35f));
            Txt(TC(m, "Title", 50, 1280, 80), "DICE MANIA", 56, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            Txt(TC(m, "Subtitle", 120, 1280, 30), "SURVIVORS - prototype", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.6f), FontStyle.Normal, false);
            ui.MenuChips = Txt(TR(m, "Chips", 20, 16, 280, 26), "Chips: 0", 16, TextAnchor.MiddleRight, Gold);
            ui.MenuBest = Txt(TL(m, "Best", 20, 16, 400, 26), "", 13, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f), FontStyle.Normal, false);
            ui.DataWarning = Txt(BL(m, "DataWarning", 20, 10, 1240, 40), "", 11, TextAnchor.MiddleLeft, new Color(1f, 0.6f, 0.3f), FontStyle.Normal, false);
            var backs = new System.Collections.Generic.List<ButtonUi>();

            // Home
            var home = PanelRoot(m, "Page_Home");
            ui.PageHome = home;
            var hp = home.transform;
            ui.Play = Btn(C(hp, "PlayButton", 0, 142, 320, 56), "PLAY", 22, new Color(0.7f, 0.25f, 0.35f), Color.white);
            ui.PlayAs = Txt(C(hp, "PlayAs", 0, 101, 320, 22), "", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f), FontStyle.Normal, false);
            ui.Characters = Btn(C(hp, "CharactersButton", 0, 57, 320, 46), "Characters", 20, Slate, DarkText);
            ui.Upgrades = Btn(C(hp, "UpgradesButton", 0, 3, 320, 46), "Upgrades", 20, Slate, DarkText);
            ui.Unlocks = Btn(C(hp, "UnlockFacesButton", 0, -51, 320, 46), "Unlock Faces", 20, Slate, DarkText);
            ui.HowTo = Btn(C(hp, "HowToButton", 0, -105, 320, 46), "How to Play", 20, Slate, DarkText);
            ui.Sound = Btn(C(hp, "SoundButton", -82, -159, 156, 46), "Sound: ON", 18, Muted, Color.white);
            ui.Shake = Btn(C(hp, "ShakeButton", 82, -159, 156, 46), "Shake: ON", 18, Muted, Color.white);
            Txt(C(hp, "PlayHint", 0, -199, 520, 22), "ENTER / gamepad A to play", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.35f), FontStyle.Normal, false);

            // Characters
            var chars = PanelRoot(m, "Page_Characters");
            ui.PageCharacters = chars;
            Txt(TC(chars.transform, "Header", 160, 1280, 30), "CHOOSE YOUR ROLLER", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.CharacterCards = new CardSlot[6];
            for (int i = 0; i < 6; i++)
            {
                var r = C(chars.transform, "CharacterCard_" + i, -429 + i * 286, 0, 270, 300);
                var c = new CardSlot { Root = r.gameObject, Background = Img(r, Panel) };
                c.Accent = Img(TL(r, "Accent", 0, 0, 270, 6), Color.white);
                c.Title = Label(r, "Name", 12, 14, 246, 30, "Name", 22, TextAnchor.UpperLeft, Color.white, FontStyle.Bold);
                c.Body = Label(r, "Description", 12, 46, 246, 60, "", 13, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.8f));
                c.Footer = Label(r, "Stats", 12, 110, 246, 120, "", 11, TextAnchor.UpperLeft, new Color(0.8f, 0.9f, 1f));
                c.Action = Btn(TL(r, "SelectButton", 12, 248, 246, 40), "Select", 18, Slate, DarkText);
                ui.CharacterCards[i] = c;
            }
            Back(chars.transform, ui, backs);

            // Upgrades
            var ups = PanelRoot(m, "Page_Upgrades");
            ui.PageUpgrades = ups;
            Txt(TC(ups.transform, "Header", 160, 1280, 30), "PERMANENT UPGRADES", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.MetaRows = new RowSlot[12];
            for (int i = 0; i < 12; i++)
            {
                float x = -554 + (i % 3) * 374, y = 210 + (i / 3) * 76;
                var r = Node(ups.transform, "UpgradeRow_" + i, TCa, TLa, new Vector2(x, -y), new Vector2(360, 66));
                Img(r, Panel);
                ui.MetaRows[i] = new RowSlot
                {
                    Root = r.gameObject,
                    Title = Label(r, "Title", 10, 6, 230, 24, "", 16, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold),
                    Body = Label(r, "Description", 10, 32, 230, 30, "", 11, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.7f)),
                    Action = Btn(TL(r, "BuyButton", 240, 14, 110, 38), "10 chips", 16, new Color(0.25f, 0.55f, 0.3f), Color.white),
                    Status = Label(r, "Status", 240, 14, 110, 38, "MAX", 16, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f)),
                };
            }
            ui.ResetSave = Btn(BR(ups.transform, "ResetSaveButton", 20, 66, 210, 44), "Reset save", 16, new Color(0.45f, 0.15f, 0.15f), Color.white);
            Txt(BR(ups.transform, "ResetHint", 20, 44, 410, 20), "(hold SHIFT and click to reset all progress)", 11, TextAnchor.MiddleRight, new Color(1, 1, 1, 0.4f), FontStyle.Normal, false);
            Back(ups.transform, ui, backs);

            // Unlock faces
            var unl = PanelRoot(m, "Page_Unlocks");
            ui.PageUnlocks = unl;
            Txt(TC(unl.transform, "Header", 160, 1280, 30), "UNLOCK FACES (adds them to the Forge pool)", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.FaceRows = new RowSlot[15];
            for (int i = 0; i < 15; i++)
            {
                float x = -582 + (i % 3) * 392, y = 210 + (i / 3) * 80;
                var r = Node(unl.transform, "FaceRow_" + i, TCa, TLa, new Vector2(x, -y), new Vector2(380, 70));
                Img(r, Panel);
                ui.FaceRows[i] = new RowSlot
                {
                    Root = r.gameObject,
                    Accent = Img(TL(r, "Accent", 0, 0, 8, 70), Color.white),
                    Title = Label(r, "Title", 16, 4, 230, 24, "", 16, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold),
                    Body = Label(r, "Description", 16, 26, 240, 44, "", 11, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.75f)),
                    Action = Btn(TL(r, "UnlockButton", 260, 16, 110, 38), "60 chips", 16, new Color(0.6f, 0.45f, 0.1f), Color.white),
                    Status = Label(r, "Status", 260, 16, 110, 38, "Unlocked", 16, TextAnchor.MiddleCenter, new Color(0.5f, 1f, 0.6f)),
                };
            }
            Back(unl.transform, ui, backs);

            // How to play
            var how = PanelRoot(m, "Page_HowTo");
            ui.PageHowTo = how;
            Txt(TC(how.transform, "Header", 160, 1280, 30), "HOW TO PLAY", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.HowToText = Txt(C(how.transform, "HowToText", 0, -50, 1120, 420), "", 16, TextAnchor.UpperLeft, Color.white);
            Back(how.transform, ui, backs);
            BuildDevPage(m, hp, ui, backs);
            BuildCodex(m, hp, ui, backs);
            ui.BackButtons = backs.ToArray();
        }

        // ================================================================== codex + tutorial

        /// <summary>Home: a CODEX column (Heroes, Enemies &amp; Bosses, Abilities) and a Tutorial button; plus the three pages.</summary>
        static void BuildCodex(Transform m, Transform home, UiRefs ui, System.Collections.Generic.List<ButtonUi> backs)
        {
            Txt(C(home, "CodexLabel", 340, 98, 240, 22), "CODEX", 15, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.6f), FontStyle.Bold);
            ui.HeroesButton = Btn(C(home, "HeroesButton", 340, 57, 240, 46), "Heroes", 20, Slate, DarkText);
            ui.BestiaryButton = Btn(C(home, "BestiaryButton", 340, 3, 240, 46), "Enemies & Bosses", 20, Slate, DarkText);
            ui.AbilitiesButton = Btn(C(home, "AbilitiesButton", 340, -51, 240, 46), "Abilities", 20, Slate, DarkText);
            ui.TutorialButton = Btn(C(home, "TutorialButton", 340, -105, 240, 46), "Tutorial", 20, new Color(0.25f, 0.55f, 0.3f), Color.white);
            ui.CodexHeroes = CodexPage(m, "Page_Heroes", "HEROES", 12, true, ui, backs);
            ui.CodexBestiary = CodexPage(m, "Page_Bestiary", "ENEMIES & BOSSES", 32, false, ui, backs);
            ui.CodexAbilities = CodexPage(m, "Page_Abilities", "ABILITIES", 96, false, ui, backs);
        }

        static CodexPageUi CodexPage(Transform m, string name, string header, int entries, bool action, UiRefs ui,
            System.Collections.Generic.List<ButtonUi> backs)
        {
            var page = PanelRoot(m, name);
            var p = page.transform;
            var c = new CodexPageUi { Root = page };
            c.Header = Txt(TC(p, "Header", 160, 1280, 34), header, 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            c.Subheader = Txt(TC(p, "SubHeader", 188, 1280, 20), "", 13, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.6f), FontStyle.Normal, false);

            // Left: the scrolling list.
            var list = TL(p, "List", 40, 206, 300, 392);
            Img(list, new Color(0.06f, 0.07f, 0.14f, 0.75f), null, true);
            c.List = list.gameObject.AddComponent<ScrollRect>();
            var view = Stretch(list, "Viewport");
            view.offsetMin = new Vector2(4, 4); view.offsetMax = new Vector2(-4, -4);
            view.gameObject.AddComponent<RectMask2D>();
            var content = Node(view, "Content", TLa, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, entries * 34));
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1);
            c.ListContent = content;
            c.List.viewport = view;
            c.List.content = content;
            c.List.horizontal = false;
            c.List.movementType = ScrollRect.MovementType.Clamped;
            c.List.scrollSensitivity = 34f;
            c.Entries = new CodexEntryUi[entries];
            for (int i = 0; i < entries; i++)
            {
                var r = Node(content, "Entry_" + i.ToString("00"), new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -i * 34), new Vector2(0, 32));
                r.anchorMax = new Vector2(1, 1);
                r.sizeDelta = new Vector2(0, 32);
                var b = Btn(r, "Entry", 15, PanelLight, Color.white);
                b.Label.alignment = TextAnchor.MiddleLeft;
                b.Label.fontStyle = FontStyle.Normal;
                b.Label.rectTransform.offsetMin = new Vector2(26, 0);
                b.Label.rectTransform.offsetMax = new Vector2(-6, 0);
                var sw = Img(Node(r, "Swatch", new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(12, 12)), Color.white, disc);
                c.Entries[i] = new CodexEntryUi { Root = r, Button = b, Swatch = sw };
            }

            // Right: the picked entry.
            var det = TL(p, "Detail", 360, 206, 880, 440);
            Img(det, Panel);
            c.Accent = Img(TL(det, "Accent", 0, 0, 880, 6), Color.white);
            c.PortraitBack = Img(TL(det, "PortraitBack", 16, 20, 136, 136), new Color(0.96f, 0.93f, 0.85f, 1f), disc);
            c.Portrait = Img(TL(det, "Portrait", 16, 20, 136, 136), Color.white);
            c.Portrait.preserveAspect = true;
            c.PortraitGlyph = Txt(TL(det, "PortraitGlyph", 16, 20, 136, 136), "", 54, TextAnchor.MiddleCenter, DarkText, FontStyle.Bold, false);
            c.Title = Label(det, "Title", 168, 16, 696, 40, "", 28, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            c.Tag = Label(det, "Tag", 168, 56, 696, 24, "", 15, TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.45f));
            CodexClip(det, c);
            var bodyView = TL(det, "BodyScroll", 512, 90, 352, 338);
            Img(bodyView, new Color(0, 0, 0, 0.001f), null, true);   // catches the mouse wheel
            bodyView.gameObject.AddComponent<RectMask2D>();
            c.BodyScroll = bodyView.gameObject.AddComponent<ScrollRect>();
            var bodyContent = Node(bodyView, "Content", TLa, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 340));
            bodyContent.anchorMin = new Vector2(0, 1); bodyContent.anchorMax = new Vector2(1, 1);
            bodyContent.sizeDelta = new Vector2(-12, 340);
            c.Body = Txt(bodyContent, "", 15, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.9f), FontStyle.Normal, false);
            c.Body.lineSpacing = 1.1f;
            var fit = bodyContent.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            c.BodyContent = bodyContent;
            c.BodyScroll.viewport = bodyView;
            c.BodyScroll.content = bodyContent;
            c.BodyScroll.horizontal = false;
            c.BodyScroll.movementType = ScrollRect.MovementType.Clamped;
            c.BodyScroll.scrollSensitivity = 30f;
            if (action) c.Action = Btn(TL(det, "ActionButton", 16, 170, 136, 40), "Select", 16, Slate, DarkText);
            Back(p, ui, backs);
            return c;
        }

        /// <summary>The codex detail's "in action" clip: a framed 320 x 200 picture under the title, with a caption.</summary>
        static void CodexClip(Transform det, CodexPageUi c)
        {
            c.ClipFrame = Img(TL(det, "ClipFrame", 168, 90, 328, 208), new Color(0.12f, 0.09f, 0.08f, 1f), null);
            c.Clip = TL(det, "Clip", 172, 94, 320, 200).gameObject.AddComponent<RawImage>();
            c.Clip.raycastTarget = false;
            c.ClipCaption = Label(det, "ClipCaption", 168, 300, 328, 18, "IN ACTION", 12, TextAnchor.MiddleLeft, new Color(1f, 1f, 1f, 0.55f), FontStyle.Bold);
        }

        static void Place(Component c, float x, float y, float w, float h)
        {
            if (c == null) return;
            var rt = (RectTransform)c.transform;
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>
        /// Older prefabs: adds the clip to a codex page and moves the portrait, title and text aside for it - only if they
        /// are still exactly where the builder first put them (your own layout edits are left alone).
        /// </summary>
        static bool AddCodexClip(CodexPageUi c)
        {
            if (c == null || c.Root == null || c.Clip != null || c.Portrait == null) return false;
            var det = c.Portrait.transform.parent;
            var prt = c.Portrait.rectTransform;
            if (prt.anchoredPosition == new Vector2(16, -20) && prt.sizeDelta == new Vector2(200, 200))
            {
                Place(c.PortraitBack, 16, 20, 136, 136);
                Place(c.Portrait, 16, 20, 136, 136);
                Place(c.PortraitGlyph, 16, 20, 136, 136);
                if (c.PortraitGlyph != null) c.PortraitGlyph.fontSize = 54;
                Place(c.Title, 168, 16, 696, 40);
                Place(c.Tag, 168, 56, 696, 24);
                Place(c.BodyScroll, 512, 90, 352, 338);
                if (c.Action != null && c.Action.Button != null) Place(c.Action.Button, 16, 170, 136, 40);
            }
            CodexClip(det, c);
            return true;
        }

        /// <summary>The guided tutorial: a card at the top centre with the step, a progress line and Skip, and a pointer ring.</summary>
        static void BuildTutorial(Transform t, UiRefs ui)
        {
            var root = PanelRoot(t, "Panel_Tutorial");
            var p = root.transform;
            var tu = new TutorialUi { Root = root };
            tu.Pointer = C(p, "Pointer", 0, 0, 140, 140);
            tu.PointerImage = Img(tu.Pointer, new Color(1f, 0.85f, 0.3f, 0.95f), ringThin);
            var card = TC(p, "Card", 96, 620, 108);
            tu.Card = card;
            Img(card, new Color(0.06f, 0.07f, 0.14f, 0.9f));
            tu.Accent = Img(TL(card, "Accent", 0, 0, 620, 4), Gold);
            tu.Title = Label(card, "Title", 16, 10, 470, 24, "TUTORIAL", 15, TextAnchor.MiddleLeft, Gold, FontStyle.Bold);
            tu.Body = Label(card, "Body", 16, 38, 588, 56, "", 16, TextAnchor.UpperLeft, Color.white);
            Img(TL(card, "ProgressBack", 16, 98, 588, 4), new Color(1f, 1f, 1f, 0.12f));
            tu.ProgressFill = Filled(TL(card, "ProgressFill", 16, 98, 588, 4), Gold, Image.FillMethod.Horizontal);
            tu.Skip = Btn(TR(card, "SkipButton", 10, 8, 120, 26), "Skip tutorial", 12, Muted, Color.white);
            ui.Tutorial = tu;
            root.SetActive(false);
        }

        static CardSlot OfferCard(Transform p, int i)
        {
            var r = C(p, "OfferCard_" + i, -420 + i * 280, 25, 260, 230);
            var c = new CardSlot { Root = r.gameObject, Background = Img(r, Panel, null, true) };
            var b = r.gameObject.AddComponent<Button>();
            b.targetGraphic = c.Background;
            var cols = b.colors;
            cols.highlightedColor = new Color(1.25f, 1.25f, 1.35f, 1f);
            b.colors = cols;
            c.Action = new ButtonUi { Button = b, Background = c.Background };
            c.Accent = Img(TL(r, "Accent", 0, 0, 260, 6), Color.white);
            c.Tag = Label(r, "Tag", 12, 14, 236, 20, "NEW WEAPON", 11, TextAnchor.MiddleLeft, Color.white);
            c.Title = Label(r, "Title", 12, 34, 236, 50, "Title", 22, TextAnchor.UpperLeft, Color.white, FontStyle.Bold);
            c.Body = Label(r, "Body", 12, 90, 236, 100, "", 16, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.85f));
            c.Footer = Label(r, "Key", 0, 200, 260, 24, "[" + (i + 1) + "]", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.5f));
            return c;
        }

        static void BuildLevelUp(Transform t, UiRefs ui)
        {
            var lu = PanelRoot(t, "Panel_LevelUp");
            ui.LevelUp = lu;
            var p = lu.transform;
            Img(Stretch(p, "Dim"), new Color(0f, 0f, 0f, 0.6f));
            ui.LevelUpTitle = Txt(TC(p, "Title", 100, 1280, 60), "LEVEL UP!", 48, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.4f), FontStyle.Bold);
            ui.OfferCards = new CardSlot[4];
            for (int i = 0; i < 4; i++) ui.OfferCards[i] = OfferCard(p, i);
            ui.LevelUpReroll = Btn(C(p, "RerollButton", 0, -142, 300, 44), "Reroll", 16, new Color(0.45f, 0.3f, 0.75f), Color.white);
        }

        static void BuildForge(Transform t, UiRefs ui)
        {
            var fg = PanelRoot(t, "Panel_Forge");
            ui.Forge = fg;
            var p = fg.transform;
            Img(Stretch(p, "Background"), new Color(0.02f, 0.025f, 0.06f, 0.97f));
            Txt(TC(p, "Title", 12, 1280, 44), "THE DICE FORGE", 30, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f), FontStyle.Bold);
            ui.ForgeSubtitle = Txt(TC(p, "Subtitle", 50, 1280, 22), "", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f), FontStyle.Normal, false);
            ui.ForgeGold = Txt(TR(p, "Gold", 20, 14, 280, 30), "Gold: 0", 22, TextAnchor.MiddleRight, Gold);
            ui.ForgeHp = Txt(TL(p, "Hp", 20, 14, 300, 24), "", 16, TextAnchor.MiddleLeft, new Color(1f, 0.5f, 0.5f), FontStyle.Normal, false);

            // Shop (left)
            var shop = TL(p, "Shop", 20, 90, 520, 600);
            Label(shop, "Header", 0, 0, 520, 24, "SHOP", 16, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f));
            ui.ShopRows = new ShopSlot[6];
            for (int i = 0; i < 6; i++)
            {
                var r = TL(shop, "ShopRow_" + i, 0, 26 + i * 84, 520, 78);
                var s = new ShopSlot { Root = r.gameObject, Background = Img(r, Panel) };
                s.Accent = Img(TL(r, "Accent", 0, 0, 6, 78), Color.white);
                s.Title = Label(r, "Title", 14, 6, 340, 24, "", 16, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
                s.Body = Label(r, "Body", 14, 30, 350, 46, "", 13, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.75f));
                s.Buy = Btn(TL(r, "BuyButton", 370, 8, 140, 34), "Buy", 16, new Color(0.25f, 0.55f, 0.3f), Color.white);
                s.Lock = Btn(TL(r, "LockButton", 370, 46, 140, 24), "Lock", 13, Muted, Color.white);
                s.Sold = Label(r, "Sold", 370, 24, 140, 30, "SOLD", 16, TextAnchor.MiddleCenter, Color.gray);
                ui.ShopRows[i] = s;
            }
            ui.ShopReroll = Btn(TL(shop, "RerollButton", 0, 530, 250, 40), "Reroll shop", 16, new Color(0.45f, 0.3f, 0.75f), Color.white);

            // Dice editor (right)
            var dice = TL(p, "Dice", 570, 90, 690, 620);
            ui.DiceHint = Label(dice, "Hint", 0, 0, 560, 24, "YOUR DICE - click two slots to swap faces", 16, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f));
            ui.ForgeCancel = Btn(TR(p, "CancelButton", 20, 88, 120, 26), "Cancel", 14, new Color(0.5f, 0.2f, 0.2f), Color.white);
            ui.DieRows = new DieRowUi[3];
            for (int d = 0; d < 3; d++)
            {
                var row = TL(dice, "Die_" + (d + 1), 0, 30 + d * 124, 690, 120);
                var dr = new DieRowUi { Root = row.gameObject, Slots = new DieSlotUi[6] };
                dr.Label = Label(row, "Label", 0, 0, 200, 20, "Die " + (d + 1), 13, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f));
                for (int s = 0; s < 6; s++)
                {
                    var r = TL(row, "Slot_" + (s + 1), s * 116, 20, 108, 96);
                    var bg = Img(r, PanelLight, null, true);
                    var b = r.gameObject.AddComponent<Button>();
                    b.targetGraphic = bg;
                    var cols = b.colors;
                    cols.highlightedColor = new Color(1.3f, 1.3f, 1.4f, 1f);
                    b.colors = cols;
                    dr.Slots[s] = new DieSlotUi
                    {
                        Button = b, Background = bg,
                        Face = Img(TL(r, "FaceColor", 3, 3, 102, 40), Color.white),
                        Name = Label(r, "Name", 0, 3, 108, 22, "", 15, TextAnchor.MiddleCenter, Color.black, FontStyle.Bold),
                        Pip = Label(r, "Pip", 0, 22, 108, 20, "pip " + (s + 1), 11, TextAnchor.MiddleCenter, new Color(0, 0, 0, 0.6f)),
                        Level = Label(r, "Level", 0, 46, 108, 20, "", 13, TextAnchor.MiddleCenter, Color.white),
                        Weight = Label(r, "Weight", 0, 66, 108, 20, "", 12, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f)),
                        Highlight = Img(Stretch(r, "Highlight"), new Color(1f, 0.85f, 0.3f, 0.25f)),
                    };
                    foreach (var tx in new[] { dr.Slots[s].Name, dr.Slots[s].Pip }) tx.GetComponent<Shadow>().enabled = false;
                }
                ui.DieRows[d] = dr;
            }
            ui.ForgeTooltip = Label(dice, "Tooltip", 0, 402, 690, 44, "", 13, TextAnchor.UpperLeft, new Color(0.8f, 0.9f, 1f));
            ui.BuildText = Label(dice, "Build", 0, 450, 690, 130, "", 13, TextAnchor.UpperLeft, new Color(1, 1, 1, 0.8f));
            ui.NextWaveText = Txt(BR(p, "NextWave", 20, 78, 620, 26), "", 14, TextAnchor.MiddleRight, new Color(1, 1, 1, 0.6f));
            ui.ForgeContinue = Btn(BR(p, "ContinueButton", 20, 18, 320, 52), "Start Wave >", 18, new Color(0.7f, 0.25f, 0.35f), Color.white);
        }

        static void BuildPause(Transform t, UiRefs ui)
        {
            var pz = PanelRoot(t, "Panel_Pause");
            ui.Pause = pz;
            var p = pz.transform;
            Img(Stretch(p, "Dim"), new Color(0f, 0f, 0f, 0.65f));
            Txt(TC(p, "Title", 130, 1280, 70), "PAUSED", 56, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.Resume = Btn(C(p, "ResumeButton", 0, 112, 260, 46), "Resume", 20, Slate, DarkText);
            ui.PauseSound = Btn(C(p, "SoundButton", 0, 58, 260, 46), "Sound: ON", 20, Slate, DarkText);
            ui.PauseMusic = Btn(C(p, "MusicButton", 0, 4, 260, 46), "Music: ON", 20, Slate, DarkText);
            ui.PauseShake = Btn(C(p, "ShakeButton", 0, -50, 260, 46), "Screen shake: ON", 20, Slate, DarkText);
            ui.PauseRumble = Btn(C(p, "RumbleButton", 0, -104, 260, 46), "Rumble: ON", 20, Slate, DarkText);
            ui.QuitToMenu = Btn(C(p, "QuitButton", 0, -168, 260, 46), "Quit to Menu", 20, new Color(0.55f, 0.2f, 0.25f), Color.white);
        }

        static void BuildEnd(Transform t, UiRefs ui)
        {
            var end = PanelRoot(t, "Panel_End");
            ui.End = end;
            var p = end.transform;
            ui.EndTint = Img(Stretch(p, "Tint"), new Color(0.16f, 0f, 0.04f, 0.55f));
            ui.EndTitle = Txt(TC(p, "Title", 150, 1280, 90), "You Died!!", 72, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ui.EndStats = Txt(TC(p, "Stats", 238, 1280, 60), "", 16, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.85f));
            ui.EndContinue = Btn(C(p, "ContinueButton", 0, 9, 332, 66), "Continue (Endless)", 20, new Color(0.6f, 0.45f, 0.1f), Color.white);
            ui.EndRestart = Btn(C(p, "RestartButton", 0, 7, 332, 70), "ReStart", 22, Slate, DarkText);
            ui.EndExit = Btn(C(p, "ExitButton", 0, -85, 332, 70), "Exit", 22, Slate, DarkText);
        }
    }
}
