using NamePlaceThing.Bootstrap;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    public static class BootstrapSceneBuilder
    {
        #region Scene Construction
        [MenuItem("Tools/NamePlaceThing/Upgrade Bootstrap Room UI")]
        public static void UpgradeUi()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != "Assets/Game/Scenes/Bootstrap.unity")
                throw new System.InvalidOperationException("Open Bootstrap scene before upgrading its UI.");
            var root = Object.FindFirstObjectByType<BootstrapSystem>();
            var view = root.GetComponentInChildren<BootstrapUiSystem>(true);
            var canvas = view.GetComponent<Canvas>();
            if (canvas == null) throw new System.InvalidOperationException("Existing UI Canvas is required.");
            while (view.transform.childCount > 0) Object.DestroyImmediate(view.transform.GetChild(0).gameObject);
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.referenceResolution = new Vector2(960, 720);
            var background = Box("Background", view.transform, new Color(0.055f, 0.075f, 0.12f));
            Stretch(background.GetComponent<RectTransform>());
            var heading = Label(background.transform, "NAME PLACE THING — Rooms", 28, 42);
            var headingRect = heading.rectTransform;
            headingRect.anchorMin = new Vector2(0, 1); headingRect.anchorMax = Vector2.one;
            headingRect.pivot = new Vector2(0.5f, 1); headingRect.anchoredPosition = new Vector2(0, -8); headingRect.sizeDelta = new Vector2(-32, 42);
            var status = Label(background.transform, "Entry: Host a room, Refresh public rooms, or join by code.", 18, 56);
            status.name = "Status";
            status.rectTransform.anchorMin = new Vector2(0, 1); status.rectTransform.anchorMax = Vector2.one;
            status.rectTransform.pivot = new Vector2(0.5f, 1); status.rectTransform.anchoredPosition = new Vector2(0, -52); status.rectTransform.sizeDelta = new Vector2(-32, 56);
            var entry = Scroll("Entry", background.transform);
            var room = Scroll("Room", background.transform);
            var fields = new SerializedObject(view);
            Reference(fields, "EntryPanel", entry.parent.gameObject);
            Reference(fields, "WaitingPanel", room.parent.gameObject);
            Reference(fields, "Status", status);
            Reference(fields, "RoomNameInput", Input(entry, "Room name (required)", "", false));
            Reference(fields, "CapacityInput", Input(entry, "Maximum players (2–20, fixed after creation)", "2", false));
            Reference(fields, "HostButton", Button(entry, "Host Public"));
            Reference(fields, "PrivateHostButton", Button(entry, "Host Private"));
            Reference(fields, "JoinCodeInput", Input(entry, "Private join code", "", false));
            Reference(fields, "JoinButton", Button(entry, "Join by Code"));
            Reference(fields, "ReturnButton", Button(entry, "Return to Entry / Clear Connection"));
            Reference(fields, "RefreshButton", Button(entry, "Refresh Public Rooms"));
            Reference(fields, "EmptyRooms", Label(entry, "No public rooms. Host one or Refresh.", 18, 42));
            var list = Group("PublicRooms", entry);
            Reference(fields, "RoomList", list);
            var roomTemplate = Button(list, "Room");
            roomTemplate.name = "RoomTemplate"; roomTemplate.gameObject.SetActive(false);
            Reference(fields, "RoomTemplate", roomTemplate);
            Reference(fields, "SessionDetails", Label(room, "", 20, 56));
            Reference(fields, "PhaseDetails", Label(room, "Waiting", 20, 48));
            Label(room, "Roster — host can click another player to Kick", 18, 36);
            var roster = Group("Roster", room);
            Reference(fields, "Roster", roster);
            var playerTemplate = Button(roster, "Player");
            playerTemplate.name = "PlayerTemplate"; playerTemplate.gameObject.SetActive(false);
            Reference(fields, "PlayerTemplate", playerTemplate);
            Reference(fields, "ReadyButton", Button(room, "Ready"));
            Reference(fields, "StartButton", Button(room, "Start Match"));
            Reference(fields, "LeaveButton", Button(room, "Leave Room"));
            Reference(fields, "RetryButton", Button(room, "Retry Public Status Publication"));
            var settingsDetails = Label(room, "Room settings - host edits while Waiting; Apply clears Ready", 18, 42);
            settingsDetails.name = "SettingsDetails";
            Reference(fields, "SettingsDetails", settingsDetails);
            Reference(fields, "RoundsInput", Input(room, "Rounds (1–26)", "3", false));
            Reference(fields, "WritingInput", Input(room, "Normal writing timer (seconds)", "60", false));
            Reference(fields, "ReviewInput", Input(room, "Review timer (seconds)", "30", false));
            Reference(fields, "TickSecondsInput", Input(room, "Tick-tick timer (seconds)", "15", false));
            Reference(fields, "TickToggle", Toggle(room, "Enable tick-tick"));
            Reference(fields, "EditToggle", Toggle(room, "Allow editing after Done"));
            Reference(fields, "MaskToggle", Toggle(room, "Mask vulgar words"));
            Label(room, "Categories: one per line, at least 3. Add/remove lines.\nName | optional description | optional examples", 18, 58);
            Reference(fields, "CategoriesInput", Input(room, "Categories", "", true));
            Reference(fields, "ApplyButton", Button(room, "Apply Settings"));
            var writing = Scroll("Writing", background.transform);
            Reference(fields, "WritingPanel", writing.parent.gameObject);
            Reference(fields, "WritingDetails", Label(writing, "Waiting for round state…", 26, 78));
            Reference(fields, "WritingClock", Label(writing, "", 24, 42));
            Reference(fields, "WritingFeedback", Label(writing, "", 18, 60));
            Reference(fields, "DoneButton", Button(writing, "Writing Done"));
            Reference(fields, "VoteButton", Button(writing, "End vote"));
            Reference(fields, "RetryDraftsButton", Button(writing, "Retry Draft Saves"));
            Reference(fields, "WritingLeaveButton", Button(writing, "Leave Room"));
            Reference(fields, "WritingRoster", Label(writing, "", 18, 60));
            var answers = Group("Answers", writing);
            Reference(fields, "AnswerList", answers);
            var answer = Input(answers, "Answers — one per line", "", true);
            answer.name = "AnswerTemplate";
            answer.GetComponent<LayoutElement>().preferredHeight = 300;
            answer.textComponent.rectTransform.offsetMin = new Vector2(10, 48);
            answer.textComponent.rectTransform.offsetMax = new Vector2(-10, -76);
            var category = Label(answer.transform, "Category", 18, 70);
            category.name = "Category";
            category.color = Color.black;
            category.rectTransform.anchorMin = new Vector2(0, 1);
            category.rectTransform.anchorMax = Vector2.one;
            category.rectTransform.pivot = new Vector2(0.5f, 1);
            category.rectTransform.sizeDelta = new Vector2(-20, 70);
            var draftStatus = Label(answer.transform, "", 17, 44);
            draftStatus.name = "DraftStatus";
            draftStatus.color = new Color(0.55f, 0.15f, 0.05f);
            draftStatus.rectTransform.anchorMin = Vector2.zero;
            draftStatus.rectTransform.anchorMax = new Vector2(1, 0);
            draftStatus.rectTransform.pivot = new Vector2(0.5f, 0);
            draftStatus.rectTransform.sizeDelta = new Vector2(-20, 44);
            answer.gameObject.SetActive(false);
            Reference(fields, "AnswerTemplate", answer);
            writing.parent.gameObject.SetActive(false);
            var review = Scroll("Review", background.transform);
            Reference(fields, "ReviewPanel", review.parent.gameObject);
            Reference(fields, "ReviewDetails", Label(review, "Waiting for review state…", 26, 80));
            Reference(fields, "ReviewClock", Label(review, "", 24, 42));
            Reference(fields, "ReviewFeedback", Label(review, "", 18, 60));
            Reference(fields, "ReviewDoneButton", Button(review, "Review Done"));
            Reference(fields, "ReviewLeaveButton", Button(review, "Leave Room"));
            var reviewAnswers = Group("ReviewAnswers", review);
            Reference(fields, "ReviewAnswerList", reviewAnswers);
            var reviewAnswerTemplate = Button(reviewAnswers, "Answer — Invalid vote");
            reviewAnswerTemplate.name = "ReviewAnswerTemplate";
            reviewAnswerTemplate.GetComponent<LayoutElement>().preferredHeight = 92;
            reviewAnswerTemplate.GetComponentInChildren<Text>().resizeTextForBestFit = true;
            reviewAnswerTemplate.gameObject.SetActive(false);
            Reference(fields, "ReviewAnswerTemplate", reviewAnswerTemplate);
            var completedCategories = Label(review, "", 18, 80);
            completedCategories.alignment = TextAnchor.UpperLeft;
            Reference(fields, "CompletedCategories", completedCategories);
            review.parent.gameObject.SetActive(false);
            var results = Scroll("Results", background.transform);
            Reference(fields, "ResultsPanel", results.parent.gameObject);
            Reference(fields, "ResultsDetails", Label(results, "Waiting for round results…", 26, 80));
            Reference(fields, "ResultsClock", Label(results, "", 24, 42));
            Reference(fields, "ResultsFeedback", Label(results, "", 18, 60));
            Reference(fields, "ResultsHistoryButton", Button(results, "View completed round in History"));
            var standings = Label(results, "", 20, 180);
            standings.alignment = TextAnchor.UpperLeft;
            Reference(fields, "ResultsStandings", standings);
            Reference(fields, "ResultsLeaveButton", Button(results, "Leave Room"));
            results.parent.gameObject.SetActive(false);
            BuildRoomTools(background.transform, fields);
            fields.ApplyModifiedPropertiesWithoutUndo();
            room.parent.gameObject.SetActive(false);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        private static void BuildRoomTools(Transform parent, SerializedObject fields)
        {
            var toolbar = new GameObject("RoomTools", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            toolbar.transform.SetParent(parent, false);
            var toolbarRect = toolbar.GetComponent<RectTransform>();
            toolbarRect.anchorMin = toolbarRect.anchorMax = Vector2.one;
            toolbarRect.pivot = Vector2.one;
            toolbarRect.anchoredPosition = new Vector2(-16, -8);
            toolbarRect.sizeDelta = new Vector2(390, 42);
            var toolbarLayout = toolbar.GetComponent<HorizontalLayoutGroup>();
            toolbarLayout.spacing = 8;
            toolbarLayout.childControlWidth = true;
            toolbarLayout.childControlHeight = true;
            Reference(fields, "RoomTools", toolbar);
            Reference(fields, "ChatButton", ToolbarButton(toolbarRect, "Chat"));
            Reference(fields, "HistoryButton", ToolbarButton(toolbarRect, "History"));
            Reference(fields, "ToolsLeaveButton", ToolbarButton(toolbarRect, "Leave Room"));

            var sidebar = Box("RoomSidebar", parent, new Color(0.08f, 0.1f, 0.16f));
            var sidebarRect = sidebar.GetComponent<RectTransform>();
            sidebarRect.anchorMin = new Vector2(0.60f, 0);
            sidebarRect.anchorMax = Vector2.one;
            sidebarRect.offsetMin = new Vector2(8, 16);
            sidebarRect.offsetMax = new Vector2(-16, -116);
            var chat = Box("Chat", sidebarRect, Color.clear);
            Stretch(chat.GetComponent<RectTransform>());
            var chatRows = Scroll("Transcript", chat.transform);
            var transcript = chatRows.parent.GetComponent<ScrollRect>();
            var transcriptRect = transcript.GetComponent<RectTransform>();
            transcriptRect.offsetMin = new Vector2(0, 160);
            transcriptRect.offsetMax = new Vector2(0, -8);
            Reference(fields, "ChatPanel", chat);
            Reference(fields, "ChatScroll", transcript);
            var messageTemplate = Label(chatRows, "", 18, -1);
            messageTemplate.name = "ChatMessageTemplate";
            messageTemplate.gameObject.SetActive(false);
            Reference(fields, "ChatMessageTemplate", messageTemplate);
            Reference(fields, "ChatEmpty", Label(chatRows, "No messages yet.", 18, 36));
            var earlier = Button(chatRows, "Load earlier messages");
            earlier.transform.SetAsFirstSibling();
            Reference(fields, "ChatEarlierButton", earlier);
            var composer = Group("Composer", chat.transform);
            composer.anchorMin = Vector2.zero;
            composer.anchorMax = new Vector2(1, 0);
            composer.pivot = new Vector2(0.5f, 0);
            composer.sizeDelta = Vector2.zero;
            composer.GetComponent<VerticalLayoutGroup>().spacing = 4;
            Reference(fields, "ChatError", Label(composer, "", 16, 38));
            var input = Input(composer, null, "", false);
            input.name = "ChatInput";
            var placeholder = Label(input.transform, "Type a message", 20, 44);
            Stretch(placeholder.rectTransform);
            placeholder.rectTransform.offsetMin = new Vector2(10, 6);
            placeholder.rectTransform.offsetMax = new Vector2(-10, -6);
            placeholder.alignment = TextAnchor.UpperLeft;
            placeholder.color = new Color(0.28f, 0.29f, 0.34f);
            input.placeholder = placeholder;
            Reference(fields, "ChatInput", input);
            Reference(fields, "ChatSendButton", Button(composer, "Send"));

            var history = Scroll("History", sidebarRect);
            var historyScroll = history.parent.GetComponent<ScrollRect>();
            var historyRect = historyScroll.GetComponent<RectTransform>();
            historyRect.offsetMin = Vector2.zero;
            historyRect.offsetMax = new Vector2(-16, 0);
            var scrollbar = AddVerticalScrollbar(sidebarRect);
            var track = (RectTransform)scrollbar.transform;
            track.anchoredPosition = new Vector2(-2, 0);
            historyScroll.verticalScrollbar = scrollbar;
            Reference(fields, "HistoryScroll", historyScroll);
            var index = Group("RoundIndex", history);
            Reference(fields, "HistoryIndex", index);
            var indexTemplate = Button(index, "Round");
            indexTemplate.name = "HistoryRoundTemplate";
            indexTemplate.gameObject.SetActive(false);
            Reference(fields, "HistoryRoundTemplate", indexTemplate);
            Reference(fields, "HistoryEmpty", Label(index, "No completed rounds yet.", 18, 40));
            Reference(fields, "HistoryBackButton", Button(history, "Back to completed rounds"));
            var detail = Label(history, "", 18, -1);
            detail.name = "RoundDetails";
            detail.alignment = TextAnchor.UpperLeft;
            Reference(fields, "HistoryDetails", detail);
            var historyRows = Group("RoundSections", history);
            Reference(fields, "HistoryRows", historyRows);
            var section = Label(historyRows, "", 18, -1);
            section.name = "HistorySectionTemplate";
            section.alignment = TextAnchor.UpperLeft;
            section.gameObject.SetActive(false);
            Reference(fields, "HistorySectionTemplate", section);

            Reference(fields, "RoomSidebar", sidebar);
            sidebar.SetActive(false);
            toolbar.SetActive(false);
        }

        private static Button ToolbarButton(Transform parent, string caption)
        {
            var button = Button(parent, caption);
            var label = button.GetComponentInChildren<Text>();
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = 20;
            label.alignment = TextAnchor.MiddleCenter;
            label.rectTransform.offsetMin = new Vector2(4, 0);
            label.rectTransform.offsetMax = new Vector2(-4, 0);
            return button;
        }

        private static Scrollbar AddVerticalScrollbar(Transform parent)
        {
            var bar = Box("HistoryScrollbar", parent, new Color(0.11f, 0.15f, 0.23f));
            var rect = (RectTransform)bar.transform;
            rect.anchorMin = new Vector2(1, 0);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(1, 0.5f);
            rect.sizeDelta = new Vector2(10, -16);
            var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
            slidingArea.transform.SetParent(rect, false);
            Stretch((RectTransform)slidingArea.transform);
            var thumb = Box("Handle", slidingArea.transform, new Color(0.38f, 0.52f, 0.72f));
            var thumbRect = (RectTransform)thumb.transform;
            Stretch(thumbRect);
            var scrollbar = bar.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = thumb.GetComponent<Image>();
            scrollbar.handleRect = thumbRect;
            return scrollbar;
        }

        private static RectTransform Scroll(string name, Transform parent)
        {
            var viewport = Box(name, parent, new Color(0.08f, 0.1f, 0.16f));
            var rect = viewport.GetComponent<RectTransform>(); Stretch(rect); rect.offsetMin = new Vector2(16, 16); rect.offsetMax = new Vector2(-16, -116);
            viewport.AddComponent<RectMask2D>();
            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            var content = Group("Content", viewport.transform);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1); content.sizeDelta = Vector2.zero;
            scroll.viewport = rect; scroll.content = content;
            return content;
        }

        private static RectTransform Group(string name, Transform parent)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            item.transform.SetParent(parent, false);
            var layout = item.GetComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(14, 14, 10, 10); layout.spacing = 8; layout.childControlHeight = true; layout.childForceExpandHeight = false; layout.childControlWidth = true; layout.childForceExpandWidth = true;
            item.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return item.GetComponent<RectTransform>();
        }

        private static GameObject Box(string name, Transform parent, Color color)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(Image)); item.transform.SetParent(parent, false); item.GetComponent<Image>().color = color; return item;
        }

        private static Text Label(Transform parent, string value, int size, float height)
        {
            var item = new GameObject("Label", typeof(RectTransform), typeof(Text), typeof(LayoutElement)); item.transform.SetParent(parent, false);
            var text = item.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.text = value; text.fontSize = size; text.color = Color.white; text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false; text.supportRichText = false;
            item.GetComponent<LayoutElement>().preferredHeight = height; return text;
        }

        private static Button Button(Transform parent, string value)
        {
            var item = Box(value, parent, new Color(0.16f, 0.33f, 0.55f)); item.AddComponent<LayoutElement>().preferredHeight = 46;
            var button = item.AddComponent<Button>(); button.targetGraphic = item.GetComponent<Image>();
            var text = Label(item.transform, value, 20, 46); Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(12, 0); return button;
        }

        private static InputField Input(Transform parent, string caption, string value, bool multiline)
        {
            if (caption != null) Label(parent, caption, 18, 28);
            var item = Box(caption ?? "Input", parent, Color.white); item.AddComponent<LayoutElement>().preferredHeight = multiline ? 220 : 44;
            var input = item.AddComponent<InputField>(); input.targetGraphic = item.GetComponent<Image>();
            var text = Label(item.transform, value, 20, 44); Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(10, 6); text.rectTransform.offsetMax = new Vector2(-10, -6); text.color = Color.black; text.alignment = TextAnchor.UpperLeft;
            input.textComponent = text; input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine; input.text = value; return input;
        }

        private static Toggle Toggle(Transform parent, string caption)
        {
            var item = Box(caption, parent, new Color(0.16f, 0.2f, 0.3f)); item.AddComponent<LayoutElement>().preferredHeight = 44;
            var toggle = item.AddComponent<Toggle>(); toggle.targetGraphic = item.GetComponent<Image>();
            var check = Box("Checked", item.transform, new Color(0.3f, 0.85f, 0.5f)); var checkRect = check.GetComponent<RectTransform>(); checkRect.anchorMin = checkRect.anchorMax = new Vector2(0, 0.5f); checkRect.anchoredPosition = new Vector2(22, 0); checkRect.sizeDelta = new Vector2(24, 24); toggle.graphic = check.GetComponent<Image>();
            var text = Label(item.transform, caption, 20, 44); Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(48, 0); return toggle;
        }

        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static void Reference(SerializedObject owner, string name, Object value) { owner.FindProperty(name).objectReferenceValue = value; }
        #endregion
    }
}


