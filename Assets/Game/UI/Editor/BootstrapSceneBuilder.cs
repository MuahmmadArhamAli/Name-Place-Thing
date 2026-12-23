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
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(360, 640);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f;
            Box("Background", view.transform, Color.white);

            var column = Group("SafeArea", view.transform);
            Stretch(column);
            var columnLayout = column.GetComponent<VerticalLayoutGroup>();
            columnLayout.padding = new RectOffset(12, 12, 8, 8);
            var fields = new SerializedObject(view);
            Reference(fields, "SafeArea", column.gameObject.AddComponent<PortraitSafeArea>());
            Label(column, "NAME PLACE THING", 22, 28);
            var status = Label(column, "", 16, 40);
            status.name = "Status";
            status.gameObject.SetActive(false);
            BuildRoomToolbar(column, fields);
            var retry = Button(column, "Try Again");
            retry.gameObject.SetActive(false);
            Reference(fields, "RetryButton", retry);

            var stage = new GameObject("Stage", typeof(RectTransform), typeof(LayoutElement));
            stage.transform.SetParent(column, false);
            stage.GetComponent<LayoutElement>().flexibleHeight = 1f;
            var livePhase = new GameObject("LivePhase", typeof(RectTransform));
            livePhase.transform.SetParent(stage.transform, false);
            Stretch((RectTransform)livePhase.transform);
            Reference(fields, "LivePhase", livePhase);

            var entry = Scroll("Entry", livePhase.transform);
            var room = Scroll("Room", livePhase.transform);
            Reference(fields, "EntryPanel", entry.parent.gameObject);
            Reference(fields, "WaitingPanel", room.parent.gameObject);
            Reference(fields, "Status", status);
            var menu = Group("Main Menu", entry);
            var host = Group("Host Setup", entry);
            var browse = Group("Public Lobbies", entry);
            var code = Group("Private Code", entry);
            Reference(fields, "MainMenu", menu.gameObject);
            var subpages = fields.FindProperty("EntrySubpages");
            var pages = new[] { menu, host, browse, code };
            subpages.arraySize = pages.Length - 1;
            for (int i = 1; i < pages.Length; i++)
                subpages.GetArrayElementAtIndex(i - 1).objectReferenceValue = pages[i].gameObject;
            Navigate(menu, "Host a Room", host, pages);
            Navigate(menu, "Find a Room", browse, pages);
            Navigate(menu, "Join with Code", code, pages);
            foreach (var page in pages)
            {
                if (page == menu) continue;
                Navigate(page, "Back", menu, pages);
                page.gameObject.SetActive(false);
            }
            Reference(fields, "RoomNameInput", Input(host, "Room name", "", false));
            Reference(fields, "CapacityInput", Input(host, "How many players? (2–20)", "4", false));
            Reference(fields, "HostButton", Button(host, "Host Public Room"));
            Reference(fields, "PrivateHostButton", Button(host, "Host Private Room"));
            Reference(fields, "JoinCodeInput", Input(code, "Room code", "", false));
            Reference(fields, "JoinButton", Button(code, "Join Room"));
            var returnButton = Button(entry, "Back to Menu");
            returnButton.gameObject.SetActive(false);
            Reference(fields, "ReturnButton", returnButton);
            Reference(fields, "RefreshButton", Button(browse, "Refresh"));
            Reference(fields, "EmptyRooms", Label(browse, "Tap Refresh to find a room.", 18, 42));
            var list = Group("PublicRooms", browse);
            Reference(fields, "RoomList", list);
            var roomTemplate = Button(list, "Room");
            roomTemplate.name = "RoomTemplate"; roomTemplate.gameObject.SetActive(false);
            Reference(fields, "RoomTemplate", roomTemplate);
            Reference(fields, "SessionDetails", Label(room, "", 20, 56));
            Reference(fields, "PhaseDetails", Label(room, "", 20, 48));
            Label(room, "Players", 18, 30);
            var roster = Group("Roster", room);
            Reference(fields, "Roster", roster);
            var playerTemplate = Button(roster, "Player");
            playerTemplate.name = "PlayerTemplate"; playerTemplate.gameObject.SetActive(false);
            Reference(fields, "PlayerTemplate", playerTemplate);
            Reference(fields, "ReadyButton", Button(room, "I'm Ready!"));
            Reference(fields, "StartButton", Button(room, "Start Game"));
            Reference(fields, "LeaveButton", Button(room, "Leave Room"));
            var settingsButton = Button(room, "Game Settings");
            settingsButton.transform.SetSiblingIndex(2);
            var settings = Group("Settings", room);
            settings.SetSiblingIndex(3);
            var closeSettings = Button(settings, "Close");
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(settingsButton.onClick, settings.gameObject.SetActive, true);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(closeSettings.onClick, settings.gameObject.SetActive, false);
            settings.gameObject.SetActive(false);
            Reference(fields, "RoundsInput", Input(settings, "Rounds", "3", false));
            Reference(fields, "WritingInput", Input(settings, "Writing time (seconds)", "60", false));
            Reference(fields, "ReviewInput", Input(settings, "Checking time (seconds)", "30", false));
            Reference(fields, "TickSecondsInput", Input(settings, "Hurry-up time (seconds)", "15", false));
            Reference(fields, "TickToggle", Toggle(settings, "Hurry-up timer after first finish"));
            Reference(fields, "EditToggle", Toggle(settings, "Allow changes after finishing"));
            Reference(fields, "MaskToggle", Toggle(settings, "Hide rude words"));
            Label(settings, "Categories — one per line (at least 3)", 18, 58);
            Reference(fields, "CategoriesInput", Input(settings, "Categories", "", true));
            var settingsDetails = Label(settings, "", 18, 42);
            settingsDetails.name = "SettingsDetails";
            Reference(fields, "SettingsDetails", settingsDetails);
            Reference(fields, "ApplyButton", Button(settings, "Save Settings"));
            var writing = Scroll("Writing", livePhase.transform);
            Reference(fields, "WritingPanel", writing.parent.gameObject);
            Reference(fields, "WritingDetails", Label(writing, "", 18, 50));
            Reference(fields, "WritingClock", Label(writing, "", 18, 32));
            Reference(fields, "WritingFeedback", Label(writing, "", 18, 60));
            Reference(fields, "DoneButton", Button(writing, "I'm Done!"));
            Reference(fields, "VoteButton", Button(writing, "Vote to end round"));
            Reference(fields, "RetryDraftsButton", Button(writing, "Try Again"));
            Reference(fields, "WritingLeaveButton", Button(writing, "Leave Room"));
            Reference(fields, "WritingRoster", Label(writing, "", 18, 60));
            var answers = Group("Answers", writing);
            Reference(fields, "AnswerList", answers);
            var answer = Group("AnswerTemplate", answers);
            var category = Label(answer, "Category", 18, 28);
            category.name = "Category";
            var input = Input(answer, null, "", true);
            input.GetComponent<LayoutElement>().preferredHeight = 62;
            input.name = "Answer";
            var draftStatus = Label(answer, "", 16, 24);
            draftStatus.name = "DraftStatus";
            draftStatus.color = new Color(1f, 0.76f, 0.59f);
            answer.gameObject.SetActive(false);
            Reference(fields, "AnswerTemplate", answer);
            writing.parent.gameObject.SetActive(false);
            var review = Scroll("Review", livePhase.transform);
            Reference(fields, "ReviewPanel", review.parent.gameObject);
            Reference(fields, "ReviewDetails", Label(review, "", 18, 48));
            Reference(fields, "ReviewClock", Label(review, "", 18, 32));
            Reference(fields, "ReviewFeedback", Label(review, "", 18, 60));
            Reference(fields, "ReviewDoneButton", Button(review, "Looks Good!"));
            Reference(fields, "ReviewLeaveButton", Button(review, "Leave Room"));
            var reviewAnswers = Group("ReviewAnswers", review);
            Reference(fields, "ReviewAnswerList", reviewAnswers);
            var reviewAnswerTemplate = Button(reviewAnswers, "Answer");
            reviewAnswerTemplate.name = "ReviewAnswerTemplate";
            reviewAnswerTemplate.gameObject.SetActive(false);
            Reference(fields, "ReviewAnswerTemplate", reviewAnswerTemplate);
            var completedCategories = Label(review, "", 18, 80);
            completedCategories.alignment = TextAnchor.UpperLeft;
            Reference(fields, "CompletedCategories", completedCategories);
            review.parent.gameObject.SetActive(false);
            var results = Scroll("Results", livePhase.transform);
            Reference(fields, "ResultsPanel", results.parent.gameObject);
            Reference(fields, "ResultsDetails", Label(results, "", 18, 48));
            Reference(fields, "ResultsClock", Label(results, "", 18, 32));
            Reference(fields, "ResultsFeedback", Label(results, "", 18, 60));
            Reference(fields, "ResultsHistoryButton", Button(results, "See Answers"));
            var standings = Label(results, "", 18, 40);
            standings.alignment = TextAnchor.UpperLeft;
            Reference(fields, "ResultsStandings", standings);
            Reference(fields, "ResultsLeaveButton", Button(results, "Leave Room"));
            results.parent.gameObject.SetActive(false);
            var scoreRows = Group("Score rows", results);
            var scoreTemplate = Group("Score row template", scoreRows);
            Reference(fields, "ScoreRowTemplate", scoreTemplate);
            Label(scoreTemplate, "", 18, 40);
            scoreTemplate.gameObject.SetActive(false);
            foreach (var field in new[] { "LeaveButton", "WritingLeaveButton", "ReviewLeaveButton", "ResultsLeaveButton" })
                ((Button)fields.FindProperty(field).objectReferenceValue).gameObject.SetActive(false);
            PinActions(room, fields, "WaitingPanel", "ReadyButton", "StartButton");
            PinActions(writing, fields, "WritingPanel", "DoneButton");
            PinActions(review, fields, "ReviewPanel", "ReviewDoneButton");
            PinActions(results, fields, "ResultsPanel", "ResultsHistoryButton");
            BuildRoomTools(stage.transform, fields);
            fields.ApplyModifiedPropertiesWithoutUndo();
            ((GameObject)fields.FindProperty("WaitingPanel").objectReferenceValue).SetActive(false);
            answers.SetSiblingIndex(3);
            reviewAnswers.SetSiblingIndex(3);
            standings.transform.SetSiblingIndex(2);
            BootstrapArt.Apply(view);
            fields.Update();
            BuildLoadingOverlay(view.transform, fields);
            fields.ApplyModifiedPropertiesWithoutUndo();
            UiCanvasSplitter.Split(view);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void PinActions(RectTransform content, SerializedObject fields, string panelField, params string[] actionFields)
        {
            var viewport = (RectTransform)content.parent;
            var panel = (RectTransform)new GameObject(viewport.name + " Screen", typeof(RectTransform)).transform;
            panel.SetParent(viewport.parent, false);
            Stretch(panel);
            var active = viewport.gameObject.activeSelf;
            viewport.SetParent(panel, false);
            viewport.gameObject.SetActive(true);
            Stretch(viewport);
            viewport.offsetMin = new Vector2(0, 64);
            var actions = new GameObject("Phase actions", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            actions.transform.SetParent(panel, false);
            var footer = (RectTransform)actions.transform;
            footer.anchorMin = Vector2.zero;
            footer.anchorMax = Vector2.right;
            footer.pivot = new Vector2(.5f, 0);
            footer.sizeDelta = new Vector2(0, 56);
            footer.anchoredPosition = Vector2.zero;
            var layout = actions.GetComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.spacing = 6;
            var actionSize = actions.GetComponent<LayoutElement>();
            actionSize.minHeight = actionSize.preferredHeight = 58;
            actionSize.flexibleHeight = 0;
            foreach (var field in actionFields)
            {
                var button = (Button)fields.FindProperty(field).objectReferenceValue;
                button.transform.SetParent(actions.transform, false);
                var size = button.GetComponent<LayoutElement>();
                size.minWidth = 0;
                size.preferredWidth = 0;
                size.flexibleWidth = 1;
            }
            Reference(fields, panelField, panel.gameObject);
            panel.gameObject.SetActive(active);
        }

        private static void Navigate(Transform parent, string caption, RectTransform target, RectTransform[] pages)
        {
            var button = Button(parent, caption);
            foreach (var page in pages)
                UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(button.onClick, page.gameObject.SetActive, page == target);
        }

        private static void BuildLoadingOverlay(Transform viewport, SerializedObject fields)
        {
            var overlay = Box("Loading Overlay", viewport, new Color(0.03f, 0.2f, 0.22f, 0.72f));
            Stretch((RectTransform)overlay.transform);
            overlay.transform.SetAsLastSibling();

            var card = Box("Loading Card", overlay.transform, Color.white);
            var cardRect = (RectTransform)card.transform;
            cardRect.anchorMin = cardRect.anchorMax = new Vector2(.5f, .5f);
            cardRect.sizeDelta = new Vector2(250, 200);

            var spinner = (RectTransform)new GameObject("Spinner", typeof(RectTransform)).transform;
            spinner.SetParent(card.transform, false);
            spinner.anchorMin = spinner.anchorMax = new Vector2(.5f, 1f);
            spinner.anchoredPosition = new Vector2(0, -72);
            spinner.sizeDelta = new Vector2(76, 76);
            BuildSpinnerDots(spinner);

            var caption = Label(card.transform, "Loading…", 20, 0);
            caption.name = "Caption";
            var captionRect = caption.rectTransform;
            captionRect.anchorMin = new Vector2(0, 0);
            captionRect.anchorMax = new Vector2(1, 0);
            captionRect.pivot = new Vector2(.5f, 0);
            captionRect.anchoredPosition = new Vector2(0, 22);
            captionRect.sizeDelta = new Vector2(-24, 48);
            caption.alignment = TextAnchor.MiddleCenter;
            caption.horizontalOverflow = HorizontalWrapMode.Wrap;

            BootstrapArt.StyleLoading(card.GetComponent<Image>(), caption);
            Reference(fields, "LoadingPanel", overlay);
            Reference(fields, "LoadingSpinner", spinner);
            Reference(fields, "LoadingCaption", caption);
            overlay.SetActive(false);
        }

        private static void BuildSpinnerDots(RectTransform spinner)
        {
            const int DOT_COUNT = 10;
            const float RADIUS = 30f;
            var knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            for (int i = 0; i < DOT_COUNT; i++)
            {
                float angle = i * Mathf.PI * 2f / DOT_COUNT;
                float fade = 1f - i / (float)DOT_COUNT;
                var dotColor = new Color(0.03f, 0.68f, 0.67f, Mathf.Max(0.12f, fade));
                var dot = Box("Dot " + i, spinner, dotColor);
                var image = dot.GetComponent<Image>();
                image.sprite = knob;
                image.raycastTarget = false;
                var rect = (RectTransform)dot.transform;
                float size = Mathf.Lerp(8f, 15f, fade);
                rect.sizeDelta = new Vector2(size, size);
                var offset = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * RADIUS;
                rect.anchoredPosition = new Vector2(-offset.x, offset.y);
            }
        }

        private static void BuildRoomToolbar(Transform parent, SerializedObject fields)
        {
            var toolbar = new GameObject("RoomTools", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            toolbar.transform.SetParent(parent, false);
            var toolbarSize = toolbar.AddComponent<LayoutElement>();
            toolbarSize.minHeight = toolbarSize.preferredHeight = 48;
            toolbarSize.flexibleHeight = 0;
            var toolbarLayout = toolbar.GetComponent<HorizontalLayoutGroup>();
            toolbarLayout.spacing = 8;
            toolbarLayout.childControlWidth = true;
            toolbarLayout.childControlHeight = true;
            toolbarLayout.childForceExpandWidth = true;
            Reference(fields, "RoomTools", toolbar);
            Reference(fields, "PhaseButton", ToolbarButton(toolbar.transform, "Game"));
            Reference(fields, "ChatButton", ToolbarButton(toolbar.transform, "Chat"));
            Reference(fields, "HistoryButton", ToolbarButton(toolbar.transform, "History"));
            Reference(fields, "ToolsLeaveButton", ToolbarButton(toolbar.transform, "Leave"));
            toolbar.SetActive(false);
        }

        private static void BuildRoomTools(Transform parent, SerializedObject fields)
        {
            var tools = new GameObject("RoomToolPanels", typeof(RectTransform));
            tools.transform.SetParent(parent, false);
            Stretch((RectTransform)tools.transform);
            var chat = new GameObject("Chat", typeof(RectTransform), typeof(VerticalLayoutGroup));
            chat.transform.SetParent(tools.transform, false);
            Stretch((RectTransform)chat.transform);
            var chatLayout = chat.GetComponent<VerticalLayoutGroup>();
            chatLayout.spacing = 8;
            chatLayout.childControlWidth = true;
            chatLayout.childControlHeight = true;
            chatLayout.childForceExpandWidth = true;
            chatLayout.childForceExpandHeight = false;
            var chatRows = Scroll("Transcript", chat.transform);
            var transcript = chatRows.parent.GetComponent<ScrollRect>();
            var transcriptLayout = transcript.gameObject.AddComponent<LayoutElement>();
            transcriptLayout.preferredHeight = 0;
            transcriptLayout.flexibleHeight = 1f;
            Reference(fields, "ChatPanel", chat);
            Reference(fields, "ChatScroll", transcript);
            var messageTemplate = Group("ChatMessageTemplate", chatRows);
            Label(messageTemplate, "", 17, 44);
            messageTemplate.gameObject.SetActive(false);
            Reference(fields, "ChatMessageTemplate", messageTemplate);
            Reference(fields, "ChatEmpty", Label(chatRows, "No messages yet — say hi!", 18, 36));
            var earlier = Button(chatRows, "Show older messages");
            earlier.transform.SetAsFirstSibling();
            Reference(fields, "ChatEarlierButton", earlier);
            var composer = Group("Composer", chat.transform);
            composer.GetComponent<VerticalLayoutGroup>().spacing = 4;
            composer.gameObject.AddComponent<LayoutElement>().flexibleHeight = 0;
            Reference(fields, "ChatError", Label(composer, "", 16, 0));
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

            var history = Scroll("History", tools.transform);
            var historyScroll = history.parent.GetComponent<ScrollRect>();
            Reference(fields, "HistoryScroll", historyScroll);
            var index = Group("RoundIndex", history);
            Reference(fields, "HistoryIndex", index);
            var indexTemplate = Button(index, "Round");
            indexTemplate.name = "HistoryRoundTemplate";
            indexTemplate.gameObject.SetActive(false);
            Reference(fields, "HistoryRoundTemplate", indexTemplate);
            Reference(fields, "HistoryEmpty", Label(index, "No rounds played yet.", 18, 40));
            Reference(fields, "HistoryBackButton", Button(history, "Back"));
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

            Reference(fields, "RoomToolPanels", tools);
            tools.SetActive(false);
        }

        private static Button ToolbarButton(Transform parent, string caption)
        {
            var button = Button(parent, caption);
            var layout = button.GetComponent<LayoutElement>();
            layout.minWidth = 0f;
            layout.preferredWidth = 0f;
            var label = button.GetComponentInChildren<Text>();
            label.fontSize = 16;
            label.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private static RectTransform Scroll(string name, Transform parent)
        {
            var viewport = Box(name, parent, new Color(0.08f, 0.1f, 0.16f));
            var rect = viewport.GetComponent<RectTransform>();
            Stretch(rect);
            viewport.AddComponent<RectMask2D>();
            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            var content = Group("Content", viewport.transform);
            content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1); content.sizeDelta = Vector2.zero;
            var contentLayout = content.GetComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(10, 10, 10, 10);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = rect; scroll.content = content;
            return content;
        }

        private static RectTransform Group(string name, Transform parent)
        {
            var item = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            item.transform.SetParent(parent, false);
            var layout = item.GetComponent<VerticalLayoutGroup>(); layout.padding = new RectOffset(0, 0, 4, 4); layout.spacing = 8; layout.childControlHeight = true; layout.childForceExpandHeight = false; layout.childControlWidth = true; layout.childForceExpandWidth = true;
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
            text.verticalOverflow = VerticalWrapMode.Overflow;
            item.GetComponent<LayoutElement>().minHeight = height; return text;
        }

        private static Button Button(Transform parent, string value)
        {
            var item = Box(value, parent, new Color(0.16f, 0.33f, 0.55f));
            item.AddComponent<LayoutElement>().minHeight = 52f;
            var layout = item.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 6, 6);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            var button = item.AddComponent<Button>();
            button.targetGraphic = item.GetComponent<Image>();
            Label(item.transform, value, 18, -1);
            return button;
        }

        private static InputField Input(Transform parent, string caption, string value, bool multiline)
        {
            if (caption != null) Label(parent, caption, 18, 28);
            var item = Box(caption ?? "Input", parent, Color.white); item.AddComponent<LayoutElement>().preferredHeight = multiline ? 176 : 52;
            var input = item.AddComponent<InputField>(); input.targetGraphic = item.GetComponent<Image>();
            var text = Label(item.transform, value, 20, 44); Stretch(text.rectTransform); text.rectTransform.offsetMin = new Vector2(10, 6); text.rectTransform.offsetMax = new Vector2(-10, -6); text.color = Color.black; text.alignment = TextAnchor.UpperLeft;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            input.textComponent = text; input.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine; input.text = value; return input;
        }

        private static Toggle Toggle(Transform parent, string caption)
        {
            var item = Box(caption, parent, new Color(0.16f, 0.2f, 0.3f)); item.AddComponent<LayoutElement>().minHeight = 52;
            var layout = item.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 8, 6, 6);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            var toggle = item.AddComponent<Toggle>(); toggle.targetGraphic = item.GetComponent<Image>();
            var check = Box("Checked", item.transform, new Color(0.3f, 0.85f, 0.5f)); var checkRect = check.GetComponent<RectTransform>(); checkRect.anchorMin = checkRect.anchorMax = new Vector2(0, 0.5f); checkRect.anchoredPosition = new Vector2(22, 0); checkRect.sizeDelta = new Vector2(24, 24); toggle.graphic = check.GetComponent<Image>();
            check.GetComponent<Image>().raycastTarget = false;
            check.AddComponent<LayoutElement>().ignoreLayout = true;
            Label(item.transform, caption, 18, -1);
            return toggle;
        }

        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        private static void Reference(SerializedObject owner, string name, Object value) { owner.FindProperty(name).objectReferenceValue = value; }
        #endregion
    }
}


