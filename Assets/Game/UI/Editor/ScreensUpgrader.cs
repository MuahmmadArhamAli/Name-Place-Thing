using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: rebuilds the screens of the open Bootstrap scene once. One Join button opens the room list,
    /// which joins by code too; settings become steppers, switches and category chips on the host screen and in the
    /// waiting room; answers become chips; the letter and a clock are pinned above the writing screen; every timer is a
    /// clock; the tab bar is thinner; buttons use the heading font; one frame holds every screen.
    /// Run it on the scene as committed before group C (it expects that layout).
    /// </summary>
    public static class ScreensUpgrader
    {
        private const string SHARED_ART = "Assets/Game/UI/Art/Shared/";
        private const string FONTS = "Assets/Fonts/";
        private const string LIVE_PHASE = "SafeArea/Stage/Pager/Page Track/LivePhase/";
        private static readonly Color INK = new Color(0.090f, 0.169f, 0.259f, 1f);
        private static readonly Color TEAL = new Color32(0, 168, 178, 255);
        private static readonly Color DARK_TEAL = new Color32(0, 148, 160, 255);
        private static readonly Color SOFT_RED = new Color32(214, 52, 64, 255);
        private static readonly Color CATEGORY_CHIP = new Color32(255, 236, 180, 255);
        private static readonly Color ANSWER_CHIP = Color.white;

        private static TMP_FontAsset _heading;
        private static TMP_FontAsset _bold;
        private static TMP_FontAsset _extraBold;
        private static TMP_FontAsset _semiBold;
        private static Material _blueMaterial;
        private static Material _redMaterial;
        private static Material _tealMaterial;
        private static Material _cardMaterial;
        private static Sprite _pill;
        private static Sprite _chip;
        private static Sprite _badge;
        private static Sprite _knob;
        private static Sprite _creamCard;

        [MenuItem("Tools/NamePlaceThing/Upgrade Screens (Request 15 C)")]
        public static void UpgradeOpenScene()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.path != "Assets/Game/Scenes/Bootstrap.unity")
                throw new System.InvalidOperationException("Open the Bootstrap scene first.");
            var view = Object.FindFirstObjectByType<BootstrapUiSystem>(FindObjectsInactive.Include);
            if (view.transform.Find(LIVE_PHASE + "Writing Screen/Pinned Header") != null)
                throw new System.InvalidOperationException("The screens are already upgraded.");

            LoadArt();
            var fields = new SerializedObject(view);
            var fieldTemplate = view.transform.Find(LIVE_PHASE + "Entry/Content/Host Setup/Room name (required)")
                .GetComponent<GameInputField>();
            UpgradeMainMenu(view.transform, fields);
            UpgradeHostSetup(view.transform, fields, fieldTemplate);
            UpgradeRoomSettings(view.transform, fields, fieldTemplate);
            UpgradeWriting(view.transform, fields, fieldTemplate);
            UpgradeTimers(view.transform, fields);
            UpgradeTabBar(view.transform);
            AddScreenFrame(view.transform);
            PolishButtons(view.transform);
            PolishSpacing(view.transform);
            fields.ApplyModifiedPropertiesWithoutUndo();
            TextFieldUpgrader.UpgradeOpenScene();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log("[Screens] Request 15 group C screens built.");
        }

        #region Art
        private static void LoadArt()
        {
            _heading = Load<TMP_FontAsset>(FONTS + "HollyBerryPop SDF.asset");
            _bold = Load<TMP_FontAsset>(FONTS + "Nunito-Bold SDF.asset");
            _extraBold = Load<TMP_FontAsset>(FONTS + "Nunito-ExtraBold SDF.asset");
            _semiBold = Load<TMP_FontAsset>(FONTS + "Nunito-SemiBold SDF.asset");
            _blueMaterial = Load<Material>(FONTS + "HollyBerryPop Blue.mat");
            _redMaterial = Load<Material>(FONTS + "HollyBerryPop Red.mat");
            _tealMaterial = Load<Material>(FONTS + "HollyBerryPop Teal.mat");
            _cardMaterial = Load<Material>(FONTS + "HollyBerryPop Card.mat");
            _pill = Load<Sprite>(SHARED_ART + "pill_white.png");
            _chip = Load<Sprite>(SHARED_ART + "chip_code.png");
            _badge = Load<Sprite>(SHARED_ART + "badge_round.png");
            _creamCard = Load<Sprite>(SHARED_ART + "cream_card.png");
            _knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        }

        private static T Load<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new System.InvalidOperationException("Missing " + path);
            return asset;
        }
        #endregion

        #region Main menu and room list
        // One Join button opens the room list, and the room list has the join-by-code field.
        private static void UpgradeMainMenu(Transform view, SerializedObject fields)
        {
            var content = view.Find(LIVE_PHASE + "Entry/Content");
            var menu = content.Find("Main Menu");
            Object.DestroyImmediate(menu.Find("Join by Code").gameObject);
            menu.Find("Public Lobbies/Label").GetComponent<TMP_Text>().text = "Join a Room";

            var browse = content.Find("Public Lobbies");
            var codePage = content.Find("Private Code");
            browse.Find("Public Lobbies Heading/Caption").GetComponent<TMP_Text>().text = "Join a Room";

            var codeCard = Rect("Join by Code Card", browse);
            codeCard.SetSiblingIndex(1);
            AddImage(codeCard.gameObject, _chip, Color.white, 2.4f);
            var cardLayout = Vertical(codeCard.gameObject, 6f, new RectOffset(14, 14, 10, 12));
            cardLayout.childForceExpandWidth = true;
            Text(codeCard, "Label", "Have a room code?", _bold, 17f, INK, TextAlignmentOptions.Left);
            var row = Rect("Code Row", codeCard);
            var rowLayout = Horizontal(row.gameObject, 8f, new RectOffset(0, 0, 0, 0));
            rowLayout.childAlignment = TextAnchor.MiddleLeft;
            var codeField = codePage.Find("Private join code");
            codeField.SetParent(row, false);
            Element(codeField.gameObject, -1f, 52f, -1f, 1f);
            var joinButton = codePage.Find("Join by Code");
            joinButton.SetParent(row, false);
            Element(joinButton.gameObject, 52f, 52f, 104f, 0f);
            joinButton.Find("Label").GetComponent<TMP_Text>().text = "Join";

            var roomsHeading = SectionLabel(browse, "Open Rooms Label", "Open rooms");
            roomsHeading.transform.SetSiblingIndex(2);
            Object.DestroyImmediate(codePage.gameObject);

            var subpages = fields.FindProperty("EntrySubpages");
            subpages.arraySize = 2;
            subpages.GetArrayElementAtIndex(0).objectReferenceValue = content.Find("Host Setup").gameObject;
            subpages.GetArrayElementAtIndex(1).objectReferenceValue = browse.gameObject;
        }
        #endregion

        #region Settings
        private static void UpgradeHostSetup(Transform view, SerializedObject fields, GameInputField fieldTemplate)
        {
            var host = view.Find(LIVE_PHASE + "Entry/Content/Host Setup");
            int index = host.Find("Capacity Row").GetSiblingIndex() + 1;
            var title = SectionLabel(host, "Game Settings Label", "Game settings");
            title.transform.SetSiblingIndex(index);
            var form = BuildSettingsForm(host, fieldTemplate);
            form.transform.SetSiblingIndex(index + 1);
            fields.FindProperty("HostSettingsForm").objectReferenceValue = form;
        }

        private static void UpgradeRoomSettings(Transform view, SerializedObject fields, GameInputField fieldTemplate)
        {
            var settings = view.Find(LIVE_PHASE + "Room Screen/Room/Content/Settings");
            var keep = new HashSet<string> { "Close settings", "SettingsDetails" };
            for (int i = settings.childCount - 1; i >= 0; i--)
            {
                var child = settings.GetChild(i);
                if (!keep.Contains(child.name)) Object.DestroyImmediate(child.gameObject);
            }

            var layout = settings.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var form = BuildSettingsForm(settings, fieldTemplate);
            form.transform.SetSiblingIndex(0);
            settings.Find("SettingsDetails").SetSiblingIndex(1);
            settings.Find("Close settings").SetSiblingIndex(2);
            fields.FindProperty("RoomSettingsForm").objectReferenceValue = form;
        }

        private static SettingsForm BuildSettingsForm(Transform parent, GameInputField fieldTemplate)
        {
            var root = Rect("Settings Form", parent);
            var layout = Vertical(root.gameObject, 8f, new RectOffset(0, 0, 0, 0));
            layout.childForceExpandWidth = true;
            var rounds = BuildStepper(root, "Rounds", "");
            var writing = BuildStepper(root, "Writing time", "s");
            var hurryUp = BuildSwitch(root, "Hurry-up timer");
            var hurryUpTime = BuildStepper(root, "Hurry-up time", "s");
            var review = BuildStepper(root, "Checking time", "s");
            var mask = BuildSwitch(root, "Hide rude words");
            Text(root, "Categories Label", "Categories (3–20)", _bold, 17f, INK, TextAlignmentOptions.Left);
            var categories = BuildChipList(root, "Categories", "+ Add", CATEGORY_CHIP, fieldTemplate, 20, 40);
            var feedback = Text(root, "Feedback", "", _bold, 15f, SOFT_RED, TextAlignmentOptions.Left);

            var form = root.gameObject.AddComponent<SettingsForm>();
            var serialized = new SerializedObject(form);
            Set(serialized, "Rounds", rounds);
            Set(serialized, "WritingTime", writing);
            Set(serialized, "ReviewTime", review);
            Set(serialized, "HurryUp", hurryUp);
            Set(serialized, "HurryUpTime", hurryUpTime);
            Set(serialized, "MaskWords", mask);
            Set(serialized, "Categories", categories);
            Set(serialized, "Feedback", feedback);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return form;
        }

        private static OptionStepper BuildStepper(Transform parent, string caption, string unit)
        {
            var row = SettingRow(parent, caption + " Stepper");
            RowLabel(row, caption);
            var minus = RoundButton(row, "Minus", "−");
            var value = Text(row, "Value", "0", _extraBold, 19f, INK, TextAlignmentOptions.Center);
            value.textWrappingMode = TextWrappingModes.NoWrap;
            Element(value.gameObject, 32f, 32f, 50f, 0f);
            var plus = RoundButton(row, "Plus", "+");

            var stepper = row.gameObject.AddComponent<OptionStepper>();
            var serialized = new SerializedObject(stepper);
            Set(serialized, "MinusButton", minus);
            Set(serialized, "PlusButton", plus);
            Set(serialized, "ValueLabel", value);
            serialized.FindProperty("Unit").stringValue = unit;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return stepper;
        }

        private static SwitchToggle BuildSwitch(Transform parent, string caption)
        {
            var row = SettingRow(parent, caption + " Switch");
            RowLabel(row, caption);
            var track = Rect("Track", row);
            var trackImage = AddImage(track.gameObject, _pill, TEAL, 3.2f);
            Element(track.gameObject, 30f, 30f, 54f, 0f);
            var knob = Rect("Knob", track);
            knob.sizeDelta = new Vector2(24f, 24f);
            var knobImage = knob.gameObject.AddComponent<Image>();
            knobImage.sprite = _knob;
            knobImage.raycastTarget = false;

            var toggle = row.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = trackImage;
            toggle.graphic = null;
            // SwitchToggle colours the track itself; the Toggle's own tint would grey out a read-only switch.
            toggle.transition = Selectable.Transition.None;
            var view = row.gameObject.AddComponent<SwitchToggle>();
            var serialized = new SerializedObject(view);
            Set(serialized, "Track", trackImage);
            Set(serialized, "Knob", knob);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return view;
        }

        // A one-line label that takes the room left in its row.
        private static void RowLabel(Transform row, string caption)
        {
            var label = Text(row, "Label", caption, _bold, 16f, INK, TextAlignmentOptions.Left);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.minWidth = 0f;
            element.preferredWidth = 1f;
            element.flexibleWidth = 1f;
        }

        private static RectTransform SettingRow(Transform parent, string name)
        {
            var row = Rect(name, parent);
            Background(row, _chip, Color.white, 2.4f);
            var layout = Horizontal(row.gameObject, 6f, new RectOffset(14, 8, 6, 6));
            layout.childAlignment = TextAnchor.MiddleLeft;
            Element(row.gameObject, 48f, 48f, -1f, -1f);
            return row;
        }

        private static Button RoundButton(Transform parent, string name, string glyph)
        {
            var rect = Rect(name, parent);
            var image = AddImage(rect.gameObject, _badge, TEAL, 1f);
            image.type = UnityEngine.UI.Image.Type.Simple;
            Element(rect.gameObject, 34f, 34f, 34f, 0f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var label = Text(rect, "Glyph", glyph, _extraBold, 24f, Color.white, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.raycastTarget = false;
            return button;
        }
        #endregion

        #region Chips
        private static ChipList BuildChipList(Transform parent, string name, string addCaption, Color chipColor,
            GameInputField fieldTemplate, int maxItems, int maxLength)
        {
            var root = Rect(name, parent);
            var flow = root.gameObject.AddComponent<ChipFlowLayout>();
            flow.childAlignment = TextAnchor.UpperLeft;

            var chip = Rect("Chip Template", root);
            ChipBackground(chip, chipColor);
            var chipLayout = Horizontal(chip.gameObject, 4f, new RectOffset(14, 6, 5, 5));
            chipLayout.childAlignment = TextAnchor.MiddleLeft;
            var label = Text(chip, "Label", "Chip", _bold, 17f, INK, TextAlignmentOptions.Left);
            label.textWrappingMode = TextWrappingModes.Normal;
            var remove = Rect("Remove", chip);
            var removeImage = AddImage(remove.gameObject, _knob, new Color(0f, 0f, 0f, 0.12f), 1f);
            removeImage.type = UnityEngine.UI.Image.Type.Simple;
            Element(remove.gameObject, 26f, 26f, 26f, 0f);
            var removeButton = remove.gameObject.AddComponent<Button>();
            removeButton.targetGraphic = removeImage;
            var cross = Text(remove, "Glyph", "×", _extraBold, 18f, INK, TextAlignmentOptions.Center);
            Stretch(cross.rectTransform);
            cross.raycastTarget = false;

            var add = Rect("Add Chip", root);
            var addImage = ChipBackground(add, TEAL);
            var addLayout = Horizontal(add.gameObject, 0f, new RectOffset(16, 16, 6, 6));
            addLayout.childAlignment = TextAnchor.MiddleCenter;
            var addButton = add.gameObject.AddComponent<Button>();
            addButton.targetGraphic = addImage;
            var addLabel = Text(add, "Label", addCaption, _heading, 17f, Color.white, TextAlignmentOptions.Center);
            addLabel.fontSharedMaterial = _tealMaterial;

            var field = Object.Instantiate(fieldTemplate.gameObject, root);
            field.name = "Add Field";
            Element(field, 44f, 44f, 10000f, -1f);
            var fieldText = field.GetComponent<GameInputField>();
            fieldText.textComponent.fontSize = 18f;
            fieldText.text = string.Empty;

            var list = root.gameObject.AddComponent<ChipList>();
            var serialized = new SerializedObject(list);
            Set(serialized, "ChipTemplate", chip);
            Set(serialized, "AddButton", addButton);
            Set(serialized, "AddField", fieldText);
            serialized.FindProperty("MaxItems").intValue = maxItems;
            serialized.FindProperty("MaxLength").intValue = maxLength;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            chip.gameObject.SetActive(false);
            Element(chip.gameObject, 34f, -1f, -1f, -1f);
            Element(add.gameObject, 34f, -1f, -1f, -1f);
            field.SetActive(false);
            return list;
        }

        // The sprite's borders would make the chip at least ~90 tall, so the picture is a child outside the layout.
        private static Image ChipBackground(RectTransform chip, Color color)
        {
            return Background(chip, _pill, color, 3f);
        }

        // A picture behind a laid-out element that does not take part in its layout.
        private static Image Background(RectTransform owner, Sprite sprite, Color color, float pixelsPerUnit)
        {
            var background = Rect("Background", owner);
            background.SetAsFirstSibling();
            Stretch(background);
            background.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return AddImage(background.gameObject, sprite, color, pixelsPerUnit);
        }
        #endregion

        #region Writing
        private static void UpgradeWriting(Transform view, SerializedObject fields, GameInputField fieldTemplate)
        {
            var screen = view.Find(LIVE_PHASE + "Writing Screen");
            var scroll = (RectTransform)screen.Find("Writing");
            var content = scroll.Find("Content");

            // The letter, round and clock stay above the scrolling answers.
            var header = Rect("Pinned Header", screen);
            header.anchorMin = new Vector2(0f, 1f);
            header.anchorMax = new Vector2(1f, 1f);
            header.pivot = new Vector2(0.5f, 1f);
            header.sizeDelta = new Vector2(0f, 78f);
            header.anchoredPosition = Vector2.zero;
            var headerImage = AddImage(header.gameObject, _creamCard, Color.white, 0.75f);
            headerImage.raycastTarget = true;
            var headerLayout = Horizontal(header.gameObject, 8f, new RectOffset(10, 12, 8, 8));
            headerLayout.childAlignment = TextAnchor.MiddleLeft;
            var summary = content.Find("Round summary");
            summary.SetParent(header, false);
            Element(summary.gameObject, -1f, -1f, -1f, 1f);
            var tile = summary.Find("Round Letter Tile");
            Element(tile.gameObject, 58f, 58f, 58f, 0f);
            var card = summary.Find("Label Card");
            card.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0f);
            var cardLayout = card.GetComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(2, 2, 2, 2);
            var details = card.Find("Label").GetComponent<TMP_Text>();
            details.fontSize = 16f;
            details.textWrappingMode = TextWrappingModes.NoWrap;
            details.overflowMode = TextOverflowModes.Ellipsis;
            var timer = BuildTimer(header, false);
            fields.FindProperty("WritingTimer").objectReferenceValue = timer;
            scroll.offsetMax = new Vector2(scroll.offsetMax.x, -84f);
            header.SetAsLastSibling();

            DestroyClockLabel(content);
            Object.DestroyImmediate(content.Find("Your Answers Heading").gameObject);

            // Each category's answers are chips.
            var template = content.Find("Answers/AnswerTemplate");
            var oldField = template.Find("Answer");
            int index = oldField.GetSiblingIndex();
            var chips = BuildChipList(template, "Answer Chips", "+ Answer", ANSWER_CHIP, fieldTemplate, 0, 256);
            chips.transform.SetSiblingIndex(index);
            Object.DestroyImmediate(oldField.gameObject);
        }

        // UiCanvasSplitter gave each old clock label its own Canvas; that is how it is found.
        private static int DestroyClockLabel(Transform content)
        {
            foreach (Transform child in content)
            {
                if (child.GetComponent<TMP_Text>() == null || child.GetComponent<Canvas>() == null) continue;
                int index = child.GetSiblingIndex();
                Object.DestroyImmediate(child.gameObject);
                return index;
            }
            throw new System.InvalidOperationException("No clock label in " + content.parent.name);
        }
        #endregion

        #region Timers
        private static void UpgradeTimers(Transform view, SerializedObject fields)
        {
            var review = view.Find(LIVE_PHASE + "Review Screen/Review/Content");
            int reviewIndex = DestroyClockLabel(review);
            var reviewTimer = BuildTimer(review, true);
            reviewTimer.transform.SetSiblingIndex(reviewIndex);
            fields.FindProperty("ReviewTimer").objectReferenceValue = reviewTimer;

            var results = view.Find(LIVE_PHASE + "Results Screen/Results/Content");
            int resultsIndex = DestroyClockLabel(results);
            var resultsTimer = BuildTimer(results, true);
            resultsTimer.transform.SetSiblingIndex(resultsIndex);
            fields.FindProperty("ResultsTimer").objectReferenceValue = resultsTimer;
        }

        // A clock face (rim, face, sweep, hand) with the seconds and an optional caption under them.
        private static TimerView BuildTimer(Transform parent, bool centered)
        {
            var root = Rect("Timer", parent);
            var layout = Horizontal(root.gameObject, 6f, new RectOffset(0, 0, 0, 0));
            layout.childAlignment = centered ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            Element(root.gameObject, 48f, 48f, -1f, 0f);

            var clock = Rect("Clock", root);
            Element(clock.gameObject, 44f, 44f, 44f, 0f);
            var crown = Rect("Crown", clock);
            crown.anchorMin = crown.anchorMax = new Vector2(0.5f, 1f);
            crown.sizeDelta = new Vector2(14f, 8f);
            crown.anchoredPosition = new Vector2(0f, 1f);
            AddImage(crown.gameObject, _pill, DARK_TEAL, 6f).raycastTarget = false;
            var rim = Rect("Rim", clock);
            Stretch(rim);
            Circle(rim, DARK_TEAL);
            var face = Rect("Face", clock);
            Stretch(face, 3f);
            Circle(face, Color.white);
            var sweep = Rect("Sweep", clock);
            Stretch(sweep, 5f);
            var sweepImage = Circle(sweep, new Color(0f, 0.66f, 0.70f, 0.45f));
            var hand = Rect("Hand", clock);
            hand.anchorMin = hand.anchorMax = new Vector2(0.5f, 0.5f);
            hand.pivot = new Vector2(0.5f, 0f);
            hand.sizeDelta = new Vector2(3f, 15f);
            hand.anchoredPosition = Vector2.zero;
            var handImage = hand.gameObject.AddComponent<Image>();
            handImage.color = INK;
            handImage.raycastTarget = false;
            var cap = Rect("Cap", clock);
            cap.anchorMin = cap.anchorMax = new Vector2(0.5f, 0.5f);
            cap.sizeDelta = new Vector2(7f, 7f);
            Circle(cap, INK);

            var readout = Rect("Readout", root);
            var readoutElement = readout.gameObject.AddComponent<LayoutElement>();
            readoutElement.minWidth = 40f;
            var readoutLayout = Vertical(readout.gameObject, -4f, new RectOffset(0, 0, 0, 0));
            readoutLayout.childAlignment = TextAnchor.MiddleLeft;
            var number = Text(readout, "Seconds", "…", _extraBold, 26f, INK, TextAlignmentOptions.Left);
            number.textWrappingMode = TextWrappingModes.NoWrap;
            var caption = Text(readout, "Caption", "", _bold, 13f, DARK_TEAL, TextAlignmentOptions.Left);
            caption.textWrappingMode = TextWrappingModes.NoWrap;

            var timer = root.gameObject.AddComponent<TimerView>();
            var serialized = new SerializedObject(timer);
            Set(serialized, "ClockFace", clock);
            Set(serialized, "Sweep", sweepImage);
            Set(serialized, "ClockHand", hand);
            Set(serialized, "Number", number);
            Set(serialized, "Caption", caption);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return timer;
        }

        private static Image Circle(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = _knob;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
        #endregion

        #region Frame and polish
        // A thinner bottom navigation bar.
        private static void UpgradeTabBar(Transform view)
        {
            var bar = view.Find("SafeArea/TabBar");
            Element(bar.gameObject, 58f, 58f, -1f, -1f);
            var layout = bar.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 3, 3);
            var background = (RectTransform)bar.Find("Bar Background");
            background.offsetMin = new Vector2(-15f, -24f);
            background.offsetMax = new Vector2(15f, 2f);
            foreach (var name in new[] { "Match", "Chat", "History" })
            {
                var tab = bar.Find(name);
                Element(tab.gameObject, 50f, 50f, 0f, 1f);
                var icon = tab.Find("Icon");
                Element(icon.gameObject, 32f, 32f, 32f, 0f);
                ((RectTransform)icon).sizeDelta = new Vector2(32f, 32f);
                var label = (RectTransform)tab.Find("Label");
                label.offsetMin = new Vector2(0f, -3f);
                label.offsetMax = new Vector2(0f, 13f);
                label.GetComponent<TMP_Text>().fontSize = 12f;
            }
        }

        // One frame behind every screen, so each screen sits in the same rounded container.
        private static void AddScreenFrame(Transform view)
        {
            var stage = view.Find("SafeArea/Stage");
            var frame = Rect("Screen Frame", stage);
            frame.SetAsFirstSibling();
            Stretch(frame, -6f);
            var image = AddImage(frame.gameObject, _creamCard, new Color(1f, 1f, 1f, 0.34f), 0.75f);
            image.raycastTarget = false;
        }

        // Every button label uses the heading font, coloured by its button, and every button darkens when pressed.
        private static void PolishButtons(Transform view)
        {
            var skip = new HashSet<string> { "RoomTemplate", "PlayerTemplate", "ReviewAnswerTemplate" };
            foreach (var button in view.GetComponentsInChildren<Button>(true))
            {
                SetPressedColors(button);
                if (skip.Contains(button.name) || button.name.StartsWith("Swatch")) continue;
                var label = button.transform.Find("Label")?.GetComponent<TMP_Text>();
                if (label == null) continue;

                var sprite = (button.targetGraphic as Image)?.sprite;
                string spriteName = sprite == null ? string.Empty : sprite.name;
                label.font = _heading;
                label.fontSharedMaterial = spriteName == "button_red" ? _redMaterial :
                    spriteName == "button_blue" ? _blueMaterial : _tealMaterial;
                label.color = Color.white;
                label.fontStyle = FontStyles.Normal;
                EditorUtility.SetDirty(label);
            }
        }

        private static void SetPressedColors(Button button)
        {
            // Only the pressed state changes: rows and tabs use the other states to look selected or locked.
            var colors = button.colors;
            colors.pressedColor = new Color(0.80f, 0.80f, 0.82f, 1f);
            colors.fadeDuration = 0.06f;
            button.colors = colors;
            EditorUtility.SetDirty(button);
        }

        private static void PolishSpacing(Transform view)
        {
            var screens = new[] { "Entry", "Room Screen/Room", "Writing Screen/Writing", "Review Screen/Review", "Results Screen/Results" };
            foreach (var path in screens)
            {
                var layout = view.Find(LIVE_PHASE + path + "/Content").GetComponent<VerticalLayoutGroup>();
                layout.spacing = 10f;
                layout.padding = new RectOffset(14, 14, 12, 16);
            }
        }
        #endregion

        #region Building blocks
        private static TextMeshProUGUI SectionLabel(Transform parent, string name, string caption)
        {
            var label = Text(parent, name, caption, _heading, 20f, DARK_TEAL, TextAlignmentOptions.Left);
            label.fontSharedMaterial = _cardMaterial;
            return label;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            gameObject.layer = parent.gameObject.layer;
            var rect = (RectTransform)gameObject.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float inset = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        private static Image AddImage(GameObject gameObject, Sprite sprite, Color color, float pixelsPerUnit)
        {
            var image = gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.type = UnityEngine.UI.Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = pixelsPerUnit;
            return image;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, string value, TMP_FontAsset font, float size,
            Color color, TextAlignmentOptions alignment)
        {
            var rect = Rect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.text = value;
            text.raycastTarget = false;
            return text;
        }

        private static HorizontalLayoutGroup Horizontal(GameObject gameObject, float spacing, RectOffset padding)
        {
            var layout = gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            return layout;
        }

        private static VerticalLayoutGroup Vertical(GameObject gameObject, float spacing, RectOffset padding)
        {
            var layout = gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            return layout;
        }

        private static void Element(GameObject gameObject, float minHeight, float preferredHeight, float preferredWidth,
            float flexibleWidth)
        {
            var element = gameObject.GetComponent<LayoutElement>();
            if (element == null) element = gameObject.AddComponent<LayoutElement>();
            element.minHeight = minHeight;
            element.preferredHeight = preferredHeight;
            element.preferredWidth = preferredWidth;
            element.flexibleWidth = flexibleWidth;
            if (preferredWidth > 0f && flexibleWidth == 0f) element.minWidth = preferredWidth;
        }

        private static void Set(SerializedObject serialized, string field, Object value)
        {
            var property = serialized.FindProperty(field);
            if (property == null) throw new System.InvalidOperationException("No field " + field);
            property.objectReferenceValue = value;
        }
        #endregion
    }
}
