using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Match;
using NamePlaceThing.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 C: the review's "score so far". A slim strip above the Looks Good button shows the local player's
    /// rank, points and gain this round; tapping it opens a sheet of ranked score rows (avatar, name, +this round,
    /// total) over the answers. The strip takes the bottom of the review instead of the scroll content, so the answers
    /// to vote on never move down. Built at runtime from the results screen's score row.
    /// </summary>
    public sealed class ReviewScoreStrip
    {
        private const float STRIP_HEIGHT = 50f;
        // Matches the review content's side padding, so the strip and sheet sit inside the frame.
        private const float SIDE_INSET = 14f;
        private const float STRIP_GAP = 6f;
        private const float SHEET_GAP = 6f;
        private const float SHEET_MAX_SHARE = 0.62f;
        private const int SHEET_PADDING = 10;
        private const float ROW_HEIGHT = 50f;
        private const float ROW_SPACING = 6f;
        private const float AVATAR_SIZE = 34f;
        private const float BADGE_SIZE = 32f;
        private const float CAPTION_SIZE = 12f;
        private const float SUMMARY_SIZE = 17f;
        private const float TOGGLE_SIZE = 14f;
        private const float TITLE_SIZE = 15f;

        private RectTransform _screen;
        private GameObject _strip;
        private GameObject _sheet;
        private RectTransform _sheetRect;
        private RectTransform _rows;
        private RectTransform _rowTemplate;
        private Image _badge;
        private TMP_Text _rank;
        private TMP_Text _summary;
        private TMP_Text _toggle;
        private readonly List<RectTransform> _rowViews = new();
        private string _rowsKey;
        private bool _open;
        private bool _visible;

        public bool IsOpen => _open;

        #region Building
        /// <param name="screen">The review screen; the strip and sheet are its children.</param>
        /// <param name="scroll">The review's scroll area, shortened so the strip never covers it.</param>
        /// <param name="rowTemplate">The results screen's score row (rank badge, avatar, name, +round, total).</param>
        /// <param name="caption">A small caption on a card, for the strip's label style.</param>
        public void Initialize(RectTransform screen, RectTransform scroll, RectTransform rowTemplate, TMP_Text caption)
        {
            _screen = screen;
            _rowTemplate = rowTemplate;
            float bottom = scroll.offsetMin.y;
            scroll.offsetMin = new Vector2(scroll.offsetMin.x, bottom + STRIP_HEIGHT + STRIP_GAP);
            var cardSprite = rowTemplate.GetComponent<Image>().sprite;
            var name = Part(rowTemplate, "Name").GetComponent<TMP_Text>();
            var total = Part(rowTemplate, "Total").GetComponent<TMP_Text>();
            BuildStrip(bottom, cardSprite, caption, name, total);
            BuildSheet(bottom + STRIP_HEIGHT + SHEET_GAP, cardSprite, caption);
            _strip.SetActive(false);
        }

        private void BuildStrip(float bottom, Sprite cardSprite, TMP_Text caption, TMP_Text name, TMP_Text total)
        {
            _strip = new GameObject("Score Strip", typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup));
            var rect = (RectTransform)_strip.transform;
            rect.SetParent(_screen, false);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(SIDE_INSET, bottom);
            rect.offsetMax = new Vector2(-SIDE_INSET, bottom + STRIP_HEIGHT);
            var image = _strip.GetComponent<Image>();
            image.sprite = cardSprite;
            image.type = Image.Type.Sliced;
            image.color = UiPalette.CARD;
            var button = _strip.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(Toggle);
            var layout = _strip.GetComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 14, 6, 6);
            layout.spacing = 8f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;

            var label = AddText(rect, "Caption", "SCORE\nSO FAR", caption, CAPTION_SIZE, UiPalette.TEAL);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.lineSpacing = -18f;
            var badge = Object.Instantiate(Part(_rowTemplate, "Rank Badge").gameObject, rect);
            badge.name = "Rank Badge";
            SetSize(badge, BADGE_SIZE, BADGE_SIZE);
            _badge = badge.GetComponent<Image>();
            _rank = badge.GetComponentInChildren<TMP_Text>(true);
            _rank.fontSize = 16f;
            _summary = AddText(rect, "Summary", string.Empty, name, SUMMARY_SIZE, UiPalette.INK);
            _summary.alignment = TextAlignmentOptions.MidlineLeft;
            _summary.textWrappingMode = TextWrappingModes.NoWrap;
            _summary.overflowMode = TextOverflowModes.Ellipsis;
            _summary.richText = true;
            _summary.GetComponent<LayoutElement>().flexibleWidth = 1f;
            _toggle = AddText(rect, "Toggle", string.Empty, total, TOGGLE_SIZE, UiPalette.TEAL);
            _toggle.alignment = TextAlignmentOptions.MidlineRight;
        }

        private void BuildSheet(float bottom, Sprite cardSprite, TMP_Text caption)
        {
            _sheet = new GameObject("Score Sheet", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            _sheetRect = (RectTransform)_sheet.transform;
            _sheetRect.SetParent(_screen, false);
            _sheetRect.anchorMin = new Vector2(0f, 0f);
            _sheetRect.anchorMax = new Vector2(1f, 0f);
            _sheetRect.pivot = new Vector2(0.5f, 0f);
            _sheetRect.offsetMin = new Vector2(SIDE_INSET, bottom);
            _sheetRect.offsetMax = new Vector2(-SIDE_INSET, bottom + ROW_HEIGHT);
            var image = _sheet.GetComponent<Image>();
            image.sprite = cardSprite;
            image.type = Image.Type.Sliced;
            image.color = UiPalette.CARD;
            // A soft edge so the sheet reads as lying on top of the answers.
            var shadow = _sheet.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.25f);
            shadow.effectDistance = new Vector2(0f, -3f);
            var layout = _sheet.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(SHEET_PADDING, SHEET_PADDING, SHEET_PADDING, SHEET_PADDING);
            layout.spacing = ROW_SPACING;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var title = AddText(_sheetRect, "Title", "SCORE SO FAR  ·  +POINTS THIS ROUND", caption, TITLE_SIZE * 0.8f, UiPalette.TEAL);
            title.alignment = TextAlignmentOptions.Center;

            var list = new GameObject("List", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            var listRect = (RectTransform)list.transform;
            listRect.SetParent(_sheetRect, false);
            list.GetComponent<LayoutElement>().flexibleHeight = 1f;
            var rows = new GameObject("Rows", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            _rows = (RectTransform)rows.transform;
            _rows.SetParent(listRect, false);
            _rows.anchorMin = new Vector2(0f, 1f);
            _rows.anchorMax = new Vector2(1f, 1f);
            _rows.pivot = new Vector2(0.5f, 1f);
            _rows.offsetMin = _rows.offsetMax = Vector2.zero;
            var rowsLayout = rows.GetComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = ROW_SPACING;
            rowsLayout.childControlWidth = rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childForceExpandHeight = false;
            rows.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = list.GetComponent<ScrollRect>();
            scroll.viewport = listRect;
            scroll.content = _rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _sheet.SetActive(false);
        }

        private static TMP_Text AddText(RectTransform parent, string name, string value, TMP_Text style, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = style.font;
            text.fontSharedMaterial = style.fontSharedMaterial;
            text.fontStyle = style.fontStyle;
            text.fontSize = size;
            text.color = color;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private static void SetSize(GameObject go, float width, float height)
        {
            var element = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            element.minWidth = element.preferredWidth = width;
            element.minHeight = element.preferredHeight = height;
            element.flexibleWidth = element.flexibleHeight = 0f;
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
        /// <summary>Shows the strip during review and keeps it and the open sheet current.</summary>
        public void Render(LobbySnapshot lobby, ulong localClientId, bool showing)
        {
            _visible = showing && lobby?.Settings != null;
            _strip.SetActive(_visible);
            if (!_visible)
            {
                SetOpen(false);
                return;
            }
            var standings = RunningScores.Build(lobby);
            string localKey = null;
            foreach (var player in lobby.Players)
                if (player.ClientId == localClientId) localKey = player.PlayerKey;
            RenderStrip(standings, localKey);
            RenderRows(standings, localKey);
        }

        public void Close() => SetOpen(false);

        private void Toggle() => SetOpen(!_open);

        private void SetOpen(bool open)
        {
            _open = open && _visible;
            _sheet.SetActive(_open);
            if (_toggle != null) _toggle.text = _open ? "Hide" : "See all";
            if (_open) _sheet.transform.SetAsLastSibling();
        }

        private void RenderStrip(ScoreRowSnapshot[] standings, string localKey)
        {
            var own = System.Array.Find(standings, row => row.PlayerKey == localKey);
            var leader = standings.Length > 0 ? standings[0] : null;
            var shown = own ?? leader;
            _badge.gameObject.SetActive(shown != null);
            if (shown == null)
            {
                _summary.text = "No points yet";
                _toggle.text = string.Empty;
                return;
            }
            _rank.text = shown.Rank.ToString();
            _badge.color = UiPalette.RankColor(shown.Rank);
            var text = new StringBuilder();
            text.Append(own != null ? "You" : Escape(shown.DisplayName));
            text.Append("  <b>").Append(shown.TotalPoints).Append("</b> pts");
            text.Append("  <color=#").Append(ColorUtility.ToHtmlStringRGB(UiPalette.GAIN)).Append(">+")
                .Append(shown.RoundPoints).Append("</color>");
            _summary.text = text.ToString();
            _toggle.text = _open ? "Hide" : "See all";
        }

        private void RenderRows(ScoreRowSnapshot[] standings, string localKey)
        {
            var key = new StringBuilder(localKey);
            foreach (var row in standings)
                key.Append('|').Append(row.PlayerKey).Append(':').Append(row.Rank).Append(':').Append(row.TotalPoints)
                    .Append(':').Append(row.RoundPoints).Append(':').Append(row.DisplayName).Append(':')
                    .Append(row.AvatarFace).Append(':').Append(row.AvatarColor);
            if (_rowsKey == key.ToString()) return;
            _rowsKey = key.ToString();
            while (_rowViews.Count < standings.Length) _rowViews.Add(CreateRow());
            for (int i = 0; i < _rowViews.Count; i++)
            {
                bool used = i < standings.Length;
                _rowViews[i].gameObject.SetActive(used);
                if (used) FillRow(_rowViews[i], standings[i], standings[i].PlayerKey == localKey);
            }
            float rowsHeight = standings.Length * ROW_HEIGHT + Mathf.Max(0, standings.Length - 1) * ROW_SPACING;
            float height = rowsHeight + SHEET_PADDING * 2 + ROW_SPACING + TITLE_SIZE + 4f;
            float limit = _screen.rect.height * SHEET_MAX_SHARE;
            if (limit > 0f) height = Mathf.Min(height, limit);
            _sheetRect.offsetMax = new Vector2(-SIDE_INSET, _sheetRect.offsetMin.y + height);
        }

        private RectTransform CreateRow()
        {
            var row = Object.Instantiate(_rowTemplate, _rows);
            row.name = "Score Row";
            var element = row.GetComponent<LayoutElement>();
            element.minHeight = element.preferredHeight = ROW_HEIGHT;
            var avatar = Part(row, "Avatar");
            if (avatar != null)
            {
                SetSize(avatar.gameObject, AVATAR_SIZE, AVATAR_SIZE);
                avatar.localScale = Vector3.one * (AVATAR_SIZE / 40f);
            }
            var badge = Part(row, "Rank Badge");
            if (badge != null) SetSize(badge.gameObject, BADGE_SIZE, BADGE_SIZE);
            var name = Part(row, "Name")?.GetComponent<TMP_Text>();
            if (name != null)
            {
                name.textWrappingMode = TextWrappingModes.NoWrap;
                name.overflowMode = TextOverflowModes.Ellipsis;
                var nameElement = name.GetComponent<LayoutElement>();
                if (nameElement != null) nameElement.flexibleWidth = 1f;
            }
            var total = Part(row, "Total")?.GetComponent<TMP_Text>();
            if (total != null) total.fontSize = 20f;
            return row;
        }

        private static void FillRow(RectTransform row, ScoreRowSnapshot score, bool own)
        {
            SetLabel(row, "Rank", score.Rank.ToString());
            SetLabel(row, "Name", Escape(string.IsNullOrEmpty(score.DisplayName) ? PlayerProfileRules.DEFAULT_NAME : score.DisplayName) + (own ? " (You)" : string.Empty));
            SetLabel(row, "Round Points", "+" + score.RoundPoints);
            SetLabel(row, "Total", score.TotalPoints.ToString());
            var badge = Part(row, "Rank Badge")?.GetComponent<Image>();
            if (badge != null) badge.color = UiPalette.RankColor(score.Rank);
            var avatar = Part(row, "Avatar")?.GetComponent<AvatarView>();
            if (avatar != null) avatar.Render(score.AvatarFace, score.AvatarColor);
            var card = row.GetComponent<Image>();
            if (card != null) card.color = own ? UiPalette.OWN_ROW : Color.white;
        }

        private static void SetLabel(Transform row, string part, string value)
        {
            var label = Part(row, part)?.GetComponent<TMP_Text>();
            if (label != null) label.text = value;
        }

        private static string Escape(string text) => (text ?? string.Empty).Replace("<", "‹");
        #endregion
    }
}
