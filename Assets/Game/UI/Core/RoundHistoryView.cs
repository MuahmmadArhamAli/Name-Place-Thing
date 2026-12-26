using System;
using System.Collections.Generic;
using NamePlaceThing.History;
using NamePlaceThing.Match;
using NamePlaceThing.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 C: one past round, interactive. Category chips and player chips (with "Everyone") choose what shows:
    /// a player's answers for that category with their marks (counts / rejected, the "no" votes) and the points, or
    /// every player's answers for the category one under another. The round's leaderboard follows. Built at runtime
    /// inside the Past rounds content from the review's answer row and the results' score row, so it looks like the
    /// rest of the game.
    /// </summary>
    public sealed class RoundHistoryView
    {
        public const string EVERYONE = "";
        private const float CHIP_HEIGHT = 36f;
        private const float CHIP_LABEL_SIZE = 16f;
        private const float CAPTION_SIZE = 13f;
        private const float TITLE_SIZE = 22f;
        private const float ANSWER_ROW_HEIGHT = 54f;
        private const float SCORE_ROW_HEIGHT = 52f;
        private const float PILL_WIDTH = 64f;
        private const int CHIP_PADDING = 14;
        private const int CARD_PADDING = 12;

        private Transform _container;
        private Button _answerTemplate;
        private RectTransform _scoreTemplate;
        private TMP_Text _captionStyle;
        private TMP_Text _chipStyle;
        private TMP_Text _titleStyle;
        private Sprite _cardSprite;
        private readonly List<GameObject> _built = new();
        private HistoryRound _detail;
        private string _localKey;
        private string _categoryId;
        private string _playerKey;

        public string SelectedCategory => _categoryId;
        public string SelectedPlayer => _playerKey;

        #region Building
        public void Initialize(Transform container, Button answerTemplate, RectTransform scoreTemplate,
            TMP_Text captionStyle, TMP_Text titleStyle)
        {
            _container = container;
            _answerTemplate = answerTemplate;
            _scoreTemplate = scoreTemplate;
            _captionStyle = captionStyle;
            _titleStyle = titleStyle;
            _chipStyle = Part(answerTemplate.transform, "Answer").GetComponent<TMP_Text>();
            _cardSprite = answerTemplate.image.sprite;
        }

        private RectTransform AddCard(string name, Transform parent)
        {
            var card = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            var rect = (RectTransform)card.transform;
            rect.SetParent(parent, false);
            var image = card.GetComponent<Image>();
            image.sprite = _cardSprite;
            image.type = Image.Type.Sliced;
            image.color = UiPalette.CARD;
            image.raycastTarget = false;
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(CARD_PADDING, CARD_PADDING, CARD_PADDING - 2, CARD_PADDING);
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        private RectTransform AddFlow(string name, Transform parent)
        {
            var flow = new GameObject(name, typeof(RectTransform), typeof(ChipFlowLayout));
            var rect = (RectTransform)flow.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private RectTransform AddColumn(string name, Transform parent, float spacing)
        {
            var column = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
            var rect = (RectTransform)column.transform;
            rect.SetParent(parent, false);
            var layout = column.GetComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        private TMP_Text AddText(Transform parent, string name, string value, TMP_Text style, float size, Color color,
            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = style.font;
            text.fontSharedMaterial = style.fontSharedMaterial;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.richText = false;
            text.text = value;
            return text;
        }

        private Button AddChip(Transform parent, string label, bool selected, Action onClick)
        {
            var chip = new GameObject("Chip " + label, typeof(RectTransform), typeof(Image), typeof(Button),
                typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            chip.transform.SetParent(parent, false);
            var image = chip.GetComponent<Image>();
            image.sprite = _cardSprite;
            image.type = Image.Type.Sliced;
            image.color = selected ? UiPalette.TEAL : Color.white;
            var layout = chip.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(CHIP_PADDING, CHIP_PADDING, 6, 6);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var element = chip.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = CHIP_HEIGHT;
            var text = AddText(chip.transform, "Label", label, _chipStyle, CHIP_LABEL_SIZE,
                selected ? Color.white : UiPalette.INK, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            // The pill sprite's own size would win the layout; the chip is as wide as its word.
            element.layoutPriority = 2;
            element.minWidth = element.preferredWidth = text.GetPreferredValues(label).x + CHIP_PADDING * 2;
            var button = chip.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick());
            return button;
        }

        private static Transform Part(Transform root, string partName)
        {
            foreach (Transform child in root)
            {
                if (child.name == partName) return child;
                var nested = Part(child, partName);
                if (nested != null) return nested;
            }
            return null;
        }
        #endregion

        #region Rendering
        /// <summary>Shows a round (null clears). A new round starts on its first category and the local player.</summary>
        public void Render(HistoryRound detail, string localPlayerKey)
        {
            if (ReferenceEquals(_detail, detail) && _localKey == localPlayerKey) return;
            bool newRound = _detail == null || detail == null || _detail.Summary.Round != detail.Summary.Round ||
                _detail.Summary.PublishedRevision != detail.Summary.PublishedRevision;
            _detail = detail;
            _localKey = localPlayerKey;
            if (detail == null)
            {
                Clear();
                return;
            }
            var players = HistoryPlayers.Order(detail);
            if (newRound || !Array.Exists(detail.Categories, item => item.Result?.CategoryId == _categoryId))
                _categoryId = detail.Categories.Length > 0 ? detail.Categories[0].Result?.CategoryId : null;
            if (newRound || _playerKey != EVERYONE && !players.Exists(player => player.PlayerKey == _playerKey))
                _playerKey = players.Exists(player => player.PlayerKey == localPlayerKey) ? localPlayerKey : EVERYONE;
            Build();
        }

        /// <summary>Chooses what shows, as tapping the chips does.</summary>
        public void Select(string categoryId, string playerKey)
        {
            if (_detail == null) return;
            if (categoryId != null) _categoryId = categoryId;
            if (playerKey != null) _playerKey = playerKey;
            Build();
        }

        public void Clear()
        {
            foreach (var go in _built)
            {
                if (go == null) continue;
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
            }
            _built.Clear();
        }

        private void Build()
        {
            Clear();
            var detail = _detail;
            var players = HistoryPlayers.Order(detail);

            var title = AddText(_container, "Round Title", "Round " + detail.Summary.Round + "  ·  Letter " + detail.Summary.Letter,
                _titleStyle, TITLE_SIZE, UiPalette.INK, TextAlignmentOptions.Center);
            _built.Add(title.gameObject);

            var picker = AddCard("History Picker", _container);
            _built.Add(picker.gameObject);
            AddText(picker, "Category Caption", "CATEGORY", _captionStyle, CAPTION_SIZE, UiPalette.TEAL, TextAlignmentOptions.Left);
            var categoryChips = AddFlow("Category Chips", picker);
            foreach (var category in detail.Categories)
            {
                string id = category.Result?.CategoryId;
                if (id == null) continue;
                AddChip(categoryChips, Label(category), id == _categoryId, () => Select(id, null));
            }
            AddText(picker, "Player Caption", "PLAYER", _captionStyle, CAPTION_SIZE, UiPalette.TEAL, TextAlignmentOptions.Left);
            var playerChips = AddFlow("Player Chips", picker);
            AddChip(playerChips, "Everyone", _playerKey == EVERYONE, () => Select(null, EVERYONE));
            foreach (var player in players)
            {
                string key = player.PlayerKey;
                AddChip(playerChips, Name(player.DisplayName) + (key == _localKey ? " (You)" : string.Empty), key == _playerKey,
                    () => Select(null, key));
            }

            var selected = Array.Find(detail.Categories, item => item.Result?.CategoryId == _categoryId);
            var answers = AddCard("History Answers", _container);
            _built.Add(answers.gameObject);
            AddText(answers, "Answers Caption", (selected == null ? string.Empty : Label(selected).ToUpperInvariant()) +
                (_playerKey == EVERYONE ? "  ·  EVERYONE" : string.Empty), _captionStyle, CAPTION_SIZE, UiPalette.TEAL,
                TextAlignmentOptions.Left);
            if (selected?.Result != null)
            {
                if (_playerKey == EVERYONE)
                    foreach (var player in players) AddEveryoneAnswers(answers, selected.Result, player);
                else
                {
                    var player = players.Find(item => item.PlayerKey == _playerKey);
                    if (player != null) AddPlayerAnswers(answers, selected.Result, player);
                }
            }

            var board = AddCard("History Leaderboard", _container);
            _built.Add(board.gameObject);
            AddText(board, "Leaderboard Caption", "LEADERBOARD AFTER THIS ROUND", _captionStyle, CAPTION_SIZE, UiPalette.TEAL,
                TextAlignmentOptions.Left);
            foreach (var score in detail.Standings ?? Array.Empty<ScoreRowSnapshot>()) AddScoreRow(board, score);
        }

        /// <summary>One player: a header with their avatar, name and points, then each of their answers.</summary>
        private void AddPlayerAnswers(Transform parent, CategoryScoreSnapshot result, ScoreRowSnapshot player)
        {
            var award = Array.Find(result.Awards, item => item.PlayerKey == player.PlayerKey);
            int points = award?.Points ?? 0;
            var header = NewAnswerRow(parent, "Player " + player.PlayerKey);
            header.targetGraphic.enabled = false;
            SetLabel(header, "Answer", Name(player.DisplayName) + (player.PlayerKey == _localKey ? " (You)" : string.Empty));
            SetLabel(header, "Status", points == 1 ? "1 point" : points + " points");
            SetColor(header, "Status", UiPalette.GAIN);
            ShowAvatar(header, player);

            var decisions = Array.FindAll(result.Decisions, item => item.PlayerKey == player.PlayerKey);
            if (decisions.Length == 0)
            {
                var none = NewAnswerRow(parent, "No Answer " + player.PlayerKey);
                SetLabel(none, "Answer", "No answer");
                SetLabel(none, "Status", "Nothing written");
                SetColor(none, "Answer", UiPalette.SOFT_INK);
                return;
            }
            foreach (var decision in decisions) AddDecision(parent, decision, award, null);
        }

        /// <summary>Everyone: one row per answer, the author's avatar and name on it, so all fit side by side.</summary>
        private void AddEveryoneAnswers(Transform parent, CategoryScoreSnapshot result, ScoreRowSnapshot player)
        {
            var award = Array.Find(result.Awards, item => item.PlayerKey == player.PlayerKey);
            string name = Name(player.DisplayName) + (player.PlayerKey == _localKey ? " (You)" : string.Empty);
            var decisions = Array.FindAll(result.Decisions, item => item.PlayerKey == player.PlayerKey);
            if (decisions.Length == 0)
            {
                var none = NewAnswerRow(parent, "No Answer " + player.PlayerKey);
                ShowAvatar(none, player);
                SetLabel(none, "Answer", "No answer");
                SetLabel(none, "Status", name);
                SetColor(none, "Answer", UiPalette.SOFT_INK);
                return;
            }
            foreach (var decision in decisions)
            {
                var row = AddDecision(parent, decision, award, name);
                ShowAvatar(row, player);
            }
        }

        private Button AddDecision(Transform parent, CompletedAnswerSnapshot decision, CategoryAwardSnapshot award, string author)
        {
            int points = award?.Points ?? 0;
            var row = NewAnswerRow(parent, "Answer " + decision.AnswerId);
            bool scored = decision.IsValid && award != null && points > 0 &&
                string.Equals(award.SelectedAnswer?.Trim(), decision.Text?.Trim(), StringComparison.OrdinalIgnoreCase);
            string mark = AnswerMark(decision, scored, points);
            SetLabel(row, "Answer", decision.Text);
            SetLabel(row, "Status", author == null ? mark : author + "  ·  " + mark);
            int threshold = (decision.EligibleOthers + 1) / 2;
            bool hasVotes = decision.EligibleOthers > 0;
            SetLabel(row, "Votes", hasVotes ? decision.InvalidVotes + "/" + threshold : null);
            ShowPart(row, "Votes Pill", hasVotes);
            SetColor(row, "Status", decision.IsValid ? scored ? UiPalette.GAIN : UiPalette.SOFT_INK : UiPalette.REJECTED);
            row.image.color = decision.IsValid ? Color.white : UiPalette.REJECTED_CARD;
            return row;
        }

        /// <summary>The line under an answer: its mark and what it scored. The pill beside it shows the "no" votes
        /// against the votes needed, as in the review.</summary>
        public static string AnswerMark(CompletedAnswerSnapshot decision, bool scored, int points)
        {
            if (!decision.IsValid) return "Rejected";
            return scored ? "Counts  ·  +" + points : "Counts  ·  not scored";
        }

        private static void ShowAvatar(Component row, ScoreRowSnapshot player)
        {
            ShowPart(row, "Avatar", true);
            Part(row.transform, "Avatar")?.GetComponent<AvatarView>()?.Render(player.AvatarFace, player.AvatarColor);
        }

        private static void SetColor(Component row, string part, Color color)
        {
            var label = Part(row.transform, part)?.GetComponent<TMP_Text>();
            if (label != null) label.color = color;
        }

        private Button NewAnswerRow(Transform parent, string name)
        {
            var row = UnityEngine.Object.Instantiate(_answerTemplate, parent);
            row.name = name;
            row.onClick = new Button.ButtonClickedEvent();
            row.interactable = false;
            // A disabled button greys its card; the history keeps the review's colours.
            row.transition = Selectable.Transition.None;
            var element = row.GetComponent<LayoutElement>();
            if (element != null) element.minHeight = element.preferredHeight = ANSWER_ROW_HEIGHT;
            ShowPart(row, "Author Icon", false);
            ShowPart(row, "Avatar", false);
            ShowPart(row, "Votes Pill", false);
            // The words get the room; the votes pill stays small.
            var words = Part(row.transform, "Text Block")?.GetComponent<LayoutElement>();
            if (words != null) words.flexibleWidth = 1f;
            var pill = Part(row.transform, "Votes Pill");
            if (pill != null)
            {
                var pillElement = pill.GetComponent<LayoutElement>() ?? pill.gameObject.AddComponent<LayoutElement>();
                pillElement.minWidth = pillElement.preferredWidth = PILL_WIDTH;
                pillElement.flexibleWidth = 0f;
            }
            row.gameObject.SetActive(true);
            return row;
        }

        private void AddScoreRow(Transform parent, ScoreRowSnapshot score)
        {
            var row = UnityEngine.Object.Instantiate(_scoreTemplate, parent);
            row.name = "Score " + score.PlayerKey;
            var element = row.GetComponent<LayoutElement>();
            if (element != null) element.minHeight = element.preferredHeight = SCORE_ROW_HEIGHT;
            bool own = score.PlayerKey == _localKey;
            SetText(row, "Rank", score.Rank.ToString());
            // The row's colour marks the local player; the name keeps the narrow card's room.
            SetText(row, "Name", Name(score.DisplayName));
            SetText(row, "Round Points", "+" + score.RoundPoints);
            SetText(row, "Total", score.TotalPoints.ToString());
            var name = Part(row, "Name")?.GetComponent<TMP_Text>();
            if (name != null)
            {
                name.textWrappingMode = TextWrappingModes.NoWrap;
                name.overflowMode = TextOverflowModes.Ellipsis;
                var nameElement = name.GetComponent<LayoutElement>();
                if (nameElement != null) nameElement.flexibleWidth = 1f;
            }
            var badge = Part(row, "Rank Badge")?.GetComponent<Image>();
            if (badge != null) badge.color = UiPalette.RankColor(score.Rank);
            Part(row, "Avatar")?.GetComponent<AvatarView>()?.Render(score.AvatarFace, score.AvatarColor);
            var card = row.GetComponent<Image>();
            if (card != null) card.color = own ? UiPalette.OWN_ROW : score.Rank == 1 ? UiPalette.FIRST_ROW : Color.white;
            row.gameObject.SetActive(true);
        }

        private static void SetLabel(Component row, string part, string value)
        {
            var target = Part(row.transform, part);
            if (target == null) return;
            var label = target.GetComponent<TMP_Text>();
            if (label != null) label.text = value ?? string.Empty;
            target.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        private static void SetText(Transform row, string part, string value)
        {
            var label = Part(row, part)?.GetComponent<TMP_Text>();
            if (label != null) label.text = value;
        }

        private static void ShowPart(Component row, string part, bool active)
        {
            var target = Part(row.transform, part);
            if (target != null) target.gameObject.SetActive(active);
        }

        private static string Label(HistoryCategory category) =>
            string.IsNullOrEmpty(category.Label) ? category.Result?.CategoryId ?? string.Empty : category.Label;

        private static string Name(string name) => string.IsNullOrEmpty(name) ? PlayerProfileRules.DEFAULT_NAME : name;
        #endregion
    }
}
