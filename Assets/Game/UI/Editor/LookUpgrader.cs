using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 B: the look pass on the open Bootstrap scene, run once. Opaque, slightly darker cards; the top UI kept
    /// at the top of the safe area; the waiting room, chat and Past rounds banners pinned above their scrolling
    /// content; every clock drawn with the stopwatch art; the game fonts as TextMesh Pro's default.
    /// </summary>
    public static class LookUpgrader
    {
        private const string SCENE = "Assets/Game/Scenes/Bootstrap.unity";
        private const string SHARED_ART = "Assets/Game/UI/Art/Shared/";
        private const string STOPWATCH = SHARED_ART + "Playful Glossy Stopwatch Icon.png";
        private const string STOPWATCH_BODY = SHARED_ART + "stopwatch_body.png";
        private const string TMP_SETTINGS = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        private const string BODY_FONT = "Assets/Fonts/Nunito-SemiBold SDF.asset";
        private const string PAGES = "SafeArea/Stage/Pager/Page Track/";
        private const string PINNED_HEADER = "Pinned Header";
        private const float HEADER_INSET = 14f;
        private const float HEADER_TOP = 10f;
        private const float HEADER_GAP = 4f;
        private const float CONTENT_TOP_PADDING = 6;
        private const int STOPWATCH_MAX_SIZE = 512;
        private const int COMPOSER_INSET = 8;
        private const float CLOCK_SIZE = 54f;
        // Where the dial sits in the stopwatch art, as shares of the clock box (the art keeps its aspect, fit to width).
        private const float DIAL_X = 0.503f;
        private const float DIAL_Y = 0.426f;
        private const float SWEEP_RADIUS = 0.235f;
        private const float HAND_HALF_WIDTH = 0.026f;
        private const float HAND_LENGTH = 0.19f;
        private const float CAP_RADIUS = 0.048f;
        private static readonly Color SWEEP_COLOR = new Color(0f, 0.66f, 0.70f, 0.33f);
        private static readonly Color HAND_COLOR = new Color32(232, 44, 70, 255);

        [MenuItem("Tools/NamePlaceThing/Upgrade Look (Request 16 B)")]
        public static void UpgradeOpenScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != SCENE) throw new System.InvalidOperationException("Open the Bootstrap scene first.");
            var view = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include);
            var root = view.transform;
            if (root.Find(PAGES + "LivePhase/Room Screen/" + PINNED_HEADER) != null)
                throw new System.InvalidOperationException("The look is already upgraded.");

            ImportStopwatchArt();
            UseGameFontByDefault();
            MakeCardsOpaque(root);
            KeepTopAtTop(root);
            PinRoomHeading(root);
            PinChatHeading(root);
            PinHistoryHeading(root);
            UseStopwatchClocks(root);
            UseStopwatchTabIcon(root);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Look] Request 16 group B look applied.");
        }

        // Found on screen after the first pass: the frame is now a light grey, so body words drawn straight on it use
        // dark ink, and the chat composer keeps its words inside the frame. Safe to run more than once.
        [MenuItem("Tools/NamePlaceThing/Fix Look Contrast (Request 16 B)")]
        public static void FixContrast()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != SCENE) throw new System.InvalidOperationException("Open the Bootstrap scene first.");
            var root = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include).transform;

            var phaseDetails = root.Find(PAGES + "LivePhase/Room Screen/Room/Content/Label").GetComponent<TMP_Text>();
            phaseDetails.color = UiPalette.INK;
            EditorUtility.SetDirty(phaseDetails);

            var composer = root.Find(PAGES + "Chat/Composer").GetComponent<VerticalLayoutGroup>();
            var padding = composer.padding;
            composer.padding = new RectOffset(COMPOSER_INSET, COMPOSER_INSET, padding.top, padding.bottom);
            EditorUtility.SetDirty(composer);
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Look] Contrast fixes applied.");
        }

        #region Art and fonts
        private static void ImportStopwatchArt()
        {
            foreach (var path in new[] { STOPWATCH, STOPWATCH_BODY })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = STOPWATCH_MAX_SIZE;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }
        }

        // Any text made without a font (by future code) gets the game's body font, not LiberationSans.
        private static void UseGameFontByDefault()
        {
            var settings = new SerializedObject(Load<TMP_Settings>(TMP_SETTINGS));
            settings.FindProperty("m_defaultFontAsset").objectReferenceValue = Load<TMP_FontAsset>(BODY_FONT);
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings.targetObject);
            AssetDatabase.SaveAssets();
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new System.InvalidOperationException("Missing " + path);
            return asset;
        }
        #endregion

        #region Cards
        // Every visible cream card becomes the one opaque card colour; the frame keeps the host's opaque grey.
        // Cards with no alpha are scroll areas and stay invisible.
        private static void MakeCardsOpaque(Transform root)
        {
            var creamCard = Load<Sprite>(SHARED_ART + "cream_card.png");
            foreach (var image in root.GetComponentsInChildren<Image>(true))
            {
                if (image.sprite != creamCard || image.color.a <= 0f) continue;

                bool frame = image.name == "Screen Frame";
                image.color = frame ? UiPalette.FRAME : UiPalette.CARD;
                EditorUtility.SetDirty(image);
            }
        }

        // If the screen is ever too short for everything, the extra spills at the bottom, never above the screen.
        private static void KeepTopAtTop(Transform root)
        {
            var layout = root.Find("SafeArea").GetComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperCenter;
            EditorUtility.SetDirty(layout);
        }
        #endregion

        #region Pinned headings
        // The waiting room: the heading moves above the scroll area, like the writing screen's pinned header.
        private static void PinRoomHeading(Transform root)
        {
            var screen = root.Find(PAGES + "LivePhase/Room Screen");
            var scroll = (RectTransform)screen.Find("Room");
            var content = scroll.Find("Content");
            var heading = (RectTransform)content.Find("Waiting Room Heading");
            float height = HeadingHeight(heading);
            var header = Rect(PINNED_HEADER, screen);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(0f, -(HEADER_TOP + height));
            header.offsetMax = Vector2.zero;
            PlaceHeading(heading, header);
            scroll.offsetMax = new Vector2(scroll.offsetMax.x, -(HEADER_TOP + height + HEADER_GAP));
            TightenTop(content);
        }

        // The chat: the heading becomes the first row of the chat page, above the transcript.
        private static void PinChatHeading(Transform root)
        {
            var page = root.Find(PAGES + "Chat");
            var content = page.Find("Transcript/Content");
            var heading = (RectTransform)content.Find("Group Chat Heading");
            float height = HeadingHeight(heading);
            var header = Rect(PINNED_HEADER, page);
            header.SetAsFirstSibling();
            var element = header.gameObject.AddComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = HEADER_TOP + height;
            element.flexibleHeight = 0f;
            PlaceHeading(heading, header);
            TightenTop(content);
        }

        // Past rounds: the page is its own scroll view, so its content moves into a viewport below the heading.
        private static void PinHistoryHeading(Transform root)
        {
            var page = (RectTransform)root.Find(PAGES + "History");
            var scroll = page.GetComponent<ScrollRect>();
            var content = (RectTransform)page.Find("Content");
            var heading = (RectTransform)content.Find("Round History Heading");
            float height = HeadingHeight(heading);

            var viewport = Rect("Viewport", page);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = Vector2.zero;
            viewport.offsetMax = new Vector2(0f, -(HEADER_TOP + height + HEADER_GAP));
            viewport.gameObject.AddComponent<RectMask2D>();
            content.SetParent(viewport, false);
            scroll.viewport = viewport;
            EditorUtility.SetDirty(scroll);

            var header = Rect(PINNED_HEADER, page);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = Vector2.one;
            header.pivot = new Vector2(0.5f, 1f);
            header.offsetMin = new Vector2(0f, -(HEADER_TOP + height));
            header.offsetMax = Vector2.zero;
            PlaceHeading(heading, header);
            TightenTop(content);
        }

        private static float HeadingHeight(RectTransform heading)
        {
            var element = heading.GetComponent<LayoutElement>();
            if (element != null && element.preferredHeight > 0f) return element.preferredHeight;
            return heading.rect.height;
        }

        private static void PlaceHeading(RectTransform heading, RectTransform header)
        {
            heading.SetParent(header, false);
            var element = heading.GetComponent<LayoutElement>();
            if (element != null) element.ignoreLayout = true;
            heading.anchorMin = Vector2.zero;
            heading.anchorMax = Vector2.one;
            heading.pivot = new Vector2(0.5f, 0.5f);
            heading.offsetMin = new Vector2(HEADER_INSET, 0f);
            heading.offsetMax = new Vector2(-HEADER_INSET, -HEADER_TOP);
        }

        private static void TightenTop(Transform content)
        {
            var layout = content.GetComponent<VerticalLayoutGroup>();
            var padding = layout.padding;
            layout.padding = new RectOffset(padding.left, padding.right, (int)CONTENT_TOP_PADDING, padding.bottom);
            EditorUtility.SetDirty(layout);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.layer = parent.gameObject.layer;
            var rect = (RectTransform)gameObject.transform;
            rect.SetParent(parent, false);
            return rect;
        }
        #endregion

        #region Clocks
        // The stopwatch art is the clock body; the sweep, hand and cap sit on its dial, so the hand still turns.
        private static void UseStopwatchClocks(Transform root)
        {
            var body = Load<Sprite>(STOPWATCH_BODY);
            foreach (var timer in root.GetComponentsInChildren<TimerView>(true))
            {
                var clock = timer.Clock;
                SetSize(clock.gameObject, CLOCK_SIZE);
                var rootElement = timer.GetComponent<LayoutElement>();
                rootElement.minHeight = Mathf.Max(rootElement.minHeight, CLOCK_SIZE);
                rootElement.preferredHeight = Mathf.Max(rootElement.preferredHeight, CLOCK_SIZE);
                EditorUtility.SetDirty(rootElement);

                clock.Find("Crown").gameObject.SetActive(false);
                clock.Find("Face").gameObject.SetActive(false);
                var rim = clock.Find("Rim").GetComponent<Image>();
                rim.sprite = body;
                rim.color = Color.white;
                rim.preserveAspect = true;
                rim.raycastTarget = false;
                EditorUtility.SetDirty(rim);

                var sweep = clock.Find("Sweep").GetComponent<Image>();
                sweep.color = SWEEP_COLOR;
                Anchor((RectTransform)sweep.transform, DIAL_X - SWEEP_RADIUS, DIAL_Y - SWEEP_RADIUS,
                    DIAL_X + SWEEP_RADIUS, DIAL_Y + SWEEP_RADIUS);
                EditorUtility.SetDirty(sweep);

                var hand = clock.Find("Hand").GetComponent<Image>();
                hand.color = HAND_COLOR;
                var handRect = (RectTransform)hand.transform;
                handRect.pivot = new Vector2(0.5f, 0f);
                Anchor(handRect, DIAL_X - HAND_HALF_WIDTH, DIAL_Y, DIAL_X + HAND_HALF_WIDTH, DIAL_Y + HAND_LENGTH);
                EditorUtility.SetDirty(hand);

                var cap = clock.Find("Cap").GetComponent<Image>();
                cap.color = HAND_COLOR;
                Anchor((RectTransform)cap.transform, DIAL_X - CAP_RADIUS, DIAL_Y - CAP_RADIUS,
                    DIAL_X + CAP_RADIUS, DIAL_Y + CAP_RADIUS);
                EditorUtility.SetDirty(cap);
            }
        }

        private static void SetSize(GameObject gameObject, float size)
        {
            var element = gameObject.GetComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = size;
            element.minHeight = element.preferredHeight = size;
            ((RectTransform)gameObject.transform).sizeDelta = new Vector2(size, size);
            EditorUtility.SetDirty(element);
        }

        private static void Anchor(RectTransform rect, float xMin, float yMin, float xMax, float yMax)
        {
            rect.anchorMin = new Vector2(xMin, yMin);
            rect.anchorMax = new Vector2(xMax, yMax);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localRotation = Quaternion.identity;
        }

        // The Past rounds tab showed a clock face; it now shows the stopwatch too.
        private static void UseStopwatchTabIcon(Transform root)
        {
            var icon = root.Find("SafeArea/TabBar/History/Icon").GetComponent<Image>();
            icon.sprite = Load<Sprite>(STOPWATCH);
            icon.preserveAspect = true;
            EditorUtility.SetDirty(icon);
        }
        #endregion
    }
}
