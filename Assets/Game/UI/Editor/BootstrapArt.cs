using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    internal static class BootstrapArt
    {
        private const string ART_PATH = "Assets/Game/UI/Art/";
        private const string HEADING_FONT_PATH = "Assets/Fonts/holly-berry-pop.regular.ttf";
        internal static readonly Color Ink = new Color32(23, 43, 66, 255);

        #region Scene Styling
        [MenuItem("Tools/NamePlaceThing/Apply Toy Box UI Art")]
        private static void ApplyToScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != "Assets/Game/Scenes/Bootstrap.unity")
                throw new System.InvalidOperationException("Open Bootstrap before applying the Toy Box art.");

            var view = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include);
            Apply(view);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        internal static void Apply(BootstrapUiSystem view)
        {
            var fields = new SerializedObject(view);
            var safeArea = Field<PortraitSafeArea>(fields, "SafeArea").transform;
            ApplyViewportBackground(view, (RectTransform)safeArea);
            safeArea.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(15, 15, 45, 24);

            var cream = Load("Shared/cream_card");
            var blue = Load("Shared/button_blue");
            var red = Load("Shared/button_red");
            foreach (var text in view.GetComponentsInChildren<Text>(true))
            {
                if (text.name == "DraftStatus") text.color = new Color32(130, 45, 25, 255);
                else if (text.color == Color.white) text.color = Ink;
            }

            foreach (var button in view.GetComponentsInChildren<Button>(true))
            {
                var label = button.GetComponentInChildren<Text>(true);
                if (label == null) continue;
                var primary = button.name == "Host a Room" || button.name == "Host Public Room" || button.name == "Join Room" ||
                    button.name == "Start Game" || button.name == "I'm Done!" || button.name == "Looks Good!";
                var row = button.name.EndsWith("Template", System.StringComparison.Ordinal);
                SetSprite((Image)button.targetGraphic, row ? cream : primary ? red : blue, row ? 12 : 18);
                if (!row)
                {
                    var size = button.GetComponent<LayoutElement>();
                    size.preferredHeight = 54;
                    size.flexibleHeight = 0;
                }
                label.alignment = row ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
                label.color = primary ? Color.white : Ink;
                label.fontStyle = row ? FontStyle.Normal : FontStyle.Bold;
                if (primary)
                {
                    label.font = HeadingFont();
                    label.fontStyle = FontStyle.Normal;
                    label.fontSize = 22;
                }
                var layout = button.GetComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(16, 16, 8, 8);
                if (button.GetComponent<LayoutElement>().preferredWidth == 0)
                    layout.padding = new RectOffset(4, 4, 8, 8);
            }

            foreach (var input in view.GetComponentsInChildren<InputField>(true))
                SetSprite((Image)input.targetGraphic, cream, 12);
            foreach (var toggle in view.GetComponentsInChildren<Toggle>(true))
                SetSprite((Image)toggle.targetGraphic, cream, 12);
            foreach (var scroll in view.GetComponentsInChildren<ScrollRect>(true))
            {
                SetSprite(scroll.GetComponent<Image>(), cream, 6);
                scroll.content.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(14, 14, 12, 14);
            }

            var title = safeArea.Find("Label");
            if (title != null && title.GetComponent<Text>().text == "NAME PLACE THING")
                title.gameObject.SetActive(false);


            var ribbon = Load("Shared/header_ribbon");
            var entry = Content(fields, "EntryPanel");
            var menu = entry.Find("Main Menu");
            SetHeading(entry.Find("Host Setup"), "Host Setup", ribbon);
            SetHeading(entry.Find("Private Code"), "Join with Code", ribbon);
            SetHeading(entry.Find("Public Lobbies"), "Find a Room", ribbon);
            var entryBackground = entry.parent.GetComponent<Image>();
            entryBackground.color = Color.clear;
            var logo = ArtRow(menu, "Toy Box Logo", Load("Shared/logo"), 168);
            logo.transform.SetAsFirstSibling();
            var tagline = SetHeading(menu, "The classic word game", cream);
            tagline.SetSiblingIndex(1);
            var taglineCard = tagline.GetComponent<Image>();
            taglineCard.preserveAspect = false;
            SetSprite(taglineCard, cream, 10);
            ArtRow(menu, "Menu Star", Load("Shared/icon_star"), 48);
            foreach (var subpage in new[] { "Host Setup", "Public Lobbies", "Private Code" })
            {
                var page = entry.Find(subpage);
                var card = page.GetComponent<Image>() ?? page.gameObject.AddComponent<Image>();
                SetSprite(card, cream, 8);
                page.GetComponent<VerticalLayoutGroup>().padding = new RectOffset(16, 16, 10, 16);
                page.Find("Back").SetAsLastSibling();
            }
            SetHeading(Content(fields, "WaitingPanel"), "Waiting Room", ribbon);
            SetHeading(Content(fields, "WritingPanel"), "Your Answers", ribbon);
            SetHeading(Content(fields, "ReviewPanel"), "Check Answers", ribbon);
            var results = Content(fields, "ResultsPanel");
            SetHeading(results, "Scores", ribbon);
            var trophy = ArtRow(results, "Score Trophy", Load("Shared/icon_trophy"), 74);
            trophy.transform.SetSiblingIndex(1);
            SetHeading(Field<ScrollRect>(fields, "ChatScroll").content, "Chat", ribbon);
            SetHeading(Field<ScrollRect>(fields, "HistoryScroll").content, "Past Rounds", ribbon);

            var writing = Content(fields, "WritingPanel");
            var roundStrip = writing.Find("Round summary") as RectTransform;
            var tile = ArtRow(roundStrip == null ? writing : roundStrip, "Round Letter Tile", Load("Letters/tile_background"), 76);
            if (roundStrip == null) tile.transform.SetSiblingIndex(1);
            var letter = ArtRow(tile.transform, "Round Letter", null, 0);
            var letterRect = letter.rectTransform;
            letterRect.anchorMin = new Vector2(.5f, .5f);
            letterRect.anchorMax = letterRect.anchorMin;
            letterRect.sizeDelta = new Vector2(76, 76);

            foreach (var field in new[] { "WaitingPanel", "WritingPanel", "ReviewPanel", "ResultsPanel" })
                Content(fields, field).parent.GetComponent<Image>().color = Color.clear;
            foreach (var field in new[] { "SessionDetails", "WritingDetails", "ReviewDetails", "ResultsDetails", "ResultsStandings" })
                Frame(Field<Text>(fields, field), cream);
            var roster = Field<RectTransform>(fields, "Roster");
            var pawn = ArtRow(roster.parent, "Player pawn", Load("Shared/icon_pawn"), 44);
            pawn.transform.SetSiblingIndex(roster.GetSiblingIndex());
            Field<ScrollRect>(fields, "ChatScroll").GetComponent<Image>().color = Color.clear;
            Field<ScrollRect>(fields, "HistoryScroll").GetComponent<Image>().color = Color.clear;
            StyleCard(Field<RectTransform>(fields, "ChatMessageTemplate"), cream);
            var answerCard = Field<RectTransform>(fields, "AnswerTemplate");
            StyleCard(answerCard, cream);
            StyleCard(Field<RectTransform>(fields, "ScoreRowTemplate"), cream);
            var scoreRows = Field<RectTransform>(fields, "ScoreRowTemplate").parent;
            scoreRows.SetSiblingIndex(Field<Text>(fields, "ResultsStandings").transform.parent.GetSiblingIndex()+1);
            var clock = Field<Text>(fields, "WritingClock");
            clock.font = HeadingFont();
            clock.fontSize = 22;
            clock.alignment = TextAnchor.MiddleCenter;
            var tileLayout = tile.GetComponent<LayoutElement>();
            tileLayout.preferredHeight = 58;
            letterRect.sizeDelta = new Vector2(58, 58);
            var detailCard = Field<Text>(fields, "WritingDetails").transform.parent;
            if (roundStrip == null)
            {
                roundStrip = (RectTransform)new GameObject("Round summary", typeof(RectTransform), typeof(HorizontalLayoutGroup)).transform;
                roundStrip.SetParent(writing, false);
                roundStrip.SetSiblingIndex(1);
                tile.transform.SetParent(roundStrip, false);
                tileLayout.minWidth = tileLayout.preferredWidth = 58;
                tileLayout.flexibleWidth = 0;
                detailCard.SetParent(roundStrip, false);
                var stripLayout = roundStrip.GetComponent<HorizontalLayoutGroup>();
                stripLayout.spacing = 6;
                stripLayout.childControlWidth = stripLayout.childControlHeight = true;
            }
            fields.FindProperty("RoundLetterTile").objectReferenceValue = tile;
            fields.FindProperty("RoundLetter").objectReferenceValue = letter;
            var sprites = fields.FindProperty("RoundLetters");
            sprites.arraySize = 26;
            for (var i = 0; i < sprites.arraySize; i++)
                sprites.GetArrayElementAtIndex(i).objectReferenceValue = Load($"Letters/letter_{(char)('A' + i)}");
            var resultsTitle = Field<Text>(fields, "ResultsDetails");
            resultsTitle.font = HeadingFont();
            resultsTitle.fontSize = 24;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void StyleLoading(Image card, Text caption)
        {
            SetSprite(card, Load("Shared/cream_card"), 12);
            card.raycastTarget = true;
            caption.font = HeadingFont();
            caption.fontSize = 22;
            caption.color = Ink;
        }
        #endregion

        #region Art Elements
        private static void Frame(Text text, Sprite cream)
        {
            if (text.transform.parent.name == text.name + " Card") return;
            var index = text.transform.GetSiblingIndex();
            var row = new GameObject(text.name + " Card", typeof(RectTransform), typeof(VerticalLayoutGroup));
            row.transform.SetParent(text.transform.parent, false);
            row.transform.SetSiblingIndex(index);
            text.transform.SetParent(row.transform, false);
            StyleCard((RectTransform)row.transform, cream);
            text.alignment = TextAnchor.MiddleLeft;
        }

        private static void StyleCard(RectTransform row, Sprite cream)
        {
            var image = row.GetComponent<Image>() ?? row.gameObject.AddComponent<Image>();
            SetSprite(image, cream, 14);
            image.raycastTarget = false;
            var layout = row.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 6, 6);
            layout.spacing = 3;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
        }

        private static T Field<T>(SerializedObject fields, string name) where T : Object
        {
            return (T)fields.FindProperty(name).objectReferenceValue;
        }

        private static RectTransform Content(SerializedObject fields, string name)
        {
            return Field<GameObject>(fields, name).GetComponentInChildren<ScrollRect>(true).content;
        }

        private static Font HeadingFont()
        {
            var font = AssetDatabase.LoadAssetAtPath<Font>(HEADING_FONT_PATH);
            if (font == null)
                throw new System.InvalidOperationException($"Missing heading font at {HEADING_FONT_PATH}.");
            return font;
        }

        private static Sprite Load(string name)
        {
            var path = ART_PATH + name + ".png";
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null)
                throw new System.InvalidOperationException($"Missing UI sprite at {path}.");
            return sprite;
        }

        internal static void ApplyViewportBackground(BootstrapUiSystem view, RectTransform safeArea)
        {
            var viewport = view.transform;
            var background = (RectTransform)viewport.Find("Background");
            safeArea.SetParent(viewport, false);
            var fill = viewport.Find("Background Fill") as RectTransform;
            if (fill == null)
            {
                var fillObject = new GameObject("Background Fill", typeof(RectTransform), typeof(Image));
                fill = (RectTransform)fillObject.transform;
                fill.SetParent(viewport, false);
            }

            var fillImage = fill.GetComponent<Image>();
            fillImage.color = new Color32(7, 174, 171, 255);
            fillImage.raycastTarget = false;
            fill.SetSiblingIndex(0);
            background.SetSiblingIndex(1);
            StretchToViewport(fill);
            StretchToViewport(background);

            var art = background.GetComponent<Image>();
            SetSprite(art, Load("Shared/panel_background"), 3);
            art.fillCenter = true;
            art.raycastTarget = false;
        }

        private static void StretchToViewport(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetSprite(Image image, Sprite sprite, float scale)
        {
            image.sprite = sprite;
            image.color = Color.white;
            image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 100f * scale / image.sprite.pixelsPerUnit;
        }

        private static Image ArtRow(Transform parent, string name, Sprite sprite, float height)
        {
            var existing = parent.Find(name);
            if (existing != null) return existing.GetComponent<Image>();

            var row = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            row.GetComponent<LayoutElement>().preferredHeight = height;
            var image = row.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private static Transform SetHeading(Transform parent, string caption, Sprite ribbon)
        {
            var background = ArtRow(parent, caption + " Heading", ribbon, 55);
            if (ribbon.name == "header_ribbon")
            {
                background.preserveAspect = false;
                SetSprite(background, ribbon, 13);
            }
            background.transform.SetAsFirstSibling();

            if (background.transform.childCount == 0)
            {
                var label = new GameObject("Caption", typeof(RectTransform), typeof(Text));
                label.transform.SetParent(background.transform, false);
                var text = label.GetComponent<Text>();
                text.rectTransform.anchorMin = new Vector2(0, 0.1f);
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = Vector2.zero;
                text.rectTransform.offsetMax = Vector2.zero;
                text.text = caption;
                text.color = Ink;
                text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
            }

            var heading = background.GetComponentInChildren<Text>(true);
            heading.font = HeadingFont();
            heading.fontStyle = FontStyle.Normal;
            heading.fontSize = 24;
            return background.transform;
        }
        #endregion
    }
}
