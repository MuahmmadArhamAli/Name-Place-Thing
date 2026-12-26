using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Match;
using NamePlaceThing.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 A: the host's one place to kick. A Players tab left of Game in the bottom bar opens a panel that lists
    /// every player (avatar, name, points, connection state) with a two-tap Kick for each, in every phase. Only the
    /// current host sees the tab, so after a host change the new host gets it. Built at runtime from the scene's own
    /// row and button templates; plain layout on purpose (group B restyles it).
    /// </summary>
    public sealed class PlayersPanel
    {
        private const float CARD_MARGIN = 14f;
        private const float CARD_TOP = 0.9f;
        private const float CARD_BOTTOM = 0.14f;
        private const int CARD_PADDING = 14;
        private const float CARD_SPACING = 10f;
        private const float ROW_SPACING = 8f;
        private const float TITLE_SIZE = 30f;
        private const float NOTE_SIZE = 14f;
        private const float KICK_WIDTH = 64f;
        private const float KICK_HEIGHT = 38f;
        private const float KICK_LABEL_SIZE = 14f;
        // The row's name keeps room next to the Kick button; the points and state wrap under each other instead.
        private const float NAME_MIN_WIDTH = 60f;
        private const float HINT_WIDTH = 70f;
        private static readonly Color DIM = new Color(0f, 0f, 0f, 0.45f);
        private static readonly Color CARD = new Color(0.98f, 0.96f, 0.92f, 1f);

        private readonly KickConfirmation _confirm = new();
        private IPlayersPanelHandler _handler;
        private Button _tab;
        private GameObject _panel;
        private Transform _rows;
        private Button _rowTemplate;
        private Button _kickTemplate;
        private string _rowsKey;
        private bool _open;
        private bool _available;
        private BootstrapPresentation _presentation;

        public Button Tab => _tab;
        public bool IsOpen => _open;

        public void Initialize(IPlayersPanelHandler handler, Button phaseTab, Transform tabBar, Button rowTemplate,
            Button kickTemplate, Button closeTemplate)
        {
            _handler = handler;
            _rowTemplate = rowTemplate;
            _kickTemplate = kickTemplate;
            CreateTab(phaseTab, rowTemplate);
            CreatePanel(tabBar, phaseTab, closeTemplate);
        }

        #region Building
        private void CreateTab(Button phaseTab, Button rowTemplate)
        {
            _tab = Object.Instantiate(phaseTab, phaseTab.transform.parent);
            _tab.name = "Players";
            _tab.transform.SetSiblingIndex(phaseTab.transform.GetSiblingIndex());
            _tab.onClick = new Button.ButtonClickedEvent();
            _tab.onClick.AddListener(Toggle);
            var label = _tab.transform.Find("Label");
            if (label != null && label.TryGetComponent<TMP_Text>(out var text)) text.text = "Players";
            var icon = _tab.transform.Find("Icon");
            var playerIcon = FindPart(rowTemplate.transform, "Player Icon");
            if (icon != null && playerIcon != null && icon.TryGetComponent<Image>(out var iconImage) &&
                playerIcon.TryGetComponent<Image>(out var source))
                iconImage.sprite = source.sprite;
            _tab.gameObject.SetActive(false);
        }

        private void CreatePanel(Transform tabBar, Button phaseTab, Button closeTemplate)
        {
            _panel = new GameObject("Players Panel", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            // The safe area lays out its children; the panel covers it instead.
            _panel.GetComponent<LayoutElement>().ignoreLayout = true;
            var panelRect = (RectTransform)_panel.transform;
            panelRect.SetParent(tabBar.parent, false);
            // Under the tab bar, so the bar stays usable while the panel is open.
            panelRect.SetSiblingIndex(tabBar.GetSiblingIndex());
            Stretch(panelRect, Vector2.zero, Vector2.one);
            _panel.GetComponent<Image>().color = DIM;
            var dim = _panel.GetComponent<Button>();
            dim.transition = Selectable.Transition.None;
            dim.onClick.AddListener(Close);

            var card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            var cardRect = (RectTransform)card.transform;
            cardRect.SetParent(panelRect, false);
            Stretch(cardRect, new Vector2(0f, CARD_BOTTOM), new Vector2(1f, CARD_TOP));
            cardRect.offsetMin = new Vector2(CARD_MARGIN, 0f);
            cardRect.offsetMax = new Vector2(-CARD_MARGIN, 0f);
            var cardImage = card.GetComponent<Image>();
            cardImage.sprite = _rowTemplate.image.sprite;
            cardImage.type = Image.Type.Sliced;
            cardImage.color = CARD;
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(CARD_PADDING, CARD_PADDING, CARD_PADDING, CARD_PADDING);
            layout.spacing = CARD_SPACING;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var headingFont = FindPart(phaseTab.transform, "Label").GetComponent<TMP_Text>();
            var bodyFont = FindPart(_rowTemplate.transform, "Hint").GetComponent<TMP_Text>();
            AddText(cardRect, "Title", "Players", headingFont, TITLE_SIZE, FindPart(_rowTemplate.transform, "Name").GetComponent<TMP_Text>().color);
            AddText(cardRect, "Note", "Tap Kick, then Sure? to remove a player. They can't come back to this room.",
                bodyFont, NOTE_SIZE, bodyFont.color);

            var list = new GameObject("List", typeof(RectTransform), typeof(RectMask2D), typeof(ScrollRect), typeof(LayoutElement));
            var listRect = (RectTransform)list.transform;
            listRect.SetParent(cardRect, false);
            list.GetComponent<LayoutElement>().flexibleHeight = 1f;
            var rows = new GameObject("Rows", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var rowsRect = (RectTransform)rows.transform;
            rowsRect.SetParent(listRect, false);
            rowsRect.anchorMin = new Vector2(0f, 1f);
            rowsRect.anchorMax = new Vector2(1f, 1f);
            rowsRect.pivot = new Vector2(0.5f, 1f);
            rowsRect.offsetMin = rowsRect.offsetMax = Vector2.zero;
            var rowsLayout = rows.GetComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = ROW_SPACING;
            rowsLayout.childControlWidth = rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childForceExpandHeight = false;
            rows.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = list.GetComponent<ScrollRect>();
            scroll.viewport = listRect;
            scroll.content = rowsRect;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            _rows = rowsRect;

            var close = Object.Instantiate(closeTemplate, cardRect);
            close.name = "Close Players";
            close.onClick = new Button.ButtonClickedEvent();
            close.onClick.AddListener(Close);
            close.interactable = true;
            close.gameObject.SetActive(true);
            var closeLabel = close.GetComponentInChildren<TMP_Text>(true);
            if (closeLabel != null) closeLabel.text = "Close";

            _panel.SetActive(false);
        }

        private static void AddText(RectTransform parent, string name, string value, TMP_Text style, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            text.font = style.font;
            text.fontSharedMaterial = style.fontSharedMaterial;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            text.text = value;
        }

        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        #endregion

        #region Rendering
        /// <summary>Shows the tab to the host only, and keeps the open panel's rows current.</summary>
        public void Render(BootstrapPresentation presentation, bool connected)
        {
            _presentation = presentation;
            _available = connected && presentation.IsHost && presentation.Lobby != null;
            _tab.gameObject.SetActive(_available);
            if (!_available && _open) SetOpen(false);
            if (!_open) return;
            RenderRows(false);
        }

        /// <summary>Called every frame while open, so an armed Kick returns to its first state when its time runs out.</summary>
        public void Tick()
        {
            if (_open) RenderRows(false);
        }

        public void Close()
        {
            if (_open) SetOpen(false);
        }

        private void Toggle()
        {
            SetOpen(!_open && _available);
        }

        private void SetOpen(bool open)
        {
            _open = open;
            _confirm.Clear();
            _rowsKey = null;
            _panel.SetActive(open);
            if (open) RenderRows(true);
            _handler.OnPlayersPanelChanged();
        }

        private void RenderRows(bool force)
        {
            var lobby = _presentation.Lobby;
            if (lobby == null) return;
            string armed = _confirm.ArmedKey(Time.unscaledTime);
            var points = PointsByPlayer(lobby);
            string key = BuildKey(lobby, armed, points);
            if (!force && key == _rowsKey) return;
            _rowsKey = key;
            foreach (Transform child in _rows)
            {
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
            foreach (var player in lobby.Players)
            {
                bool local = player.ClientId == _presentation.LocalClientId;
                string rowKey = "id:" + player.ClientId;
                ulong clientId = player.ClientId;
                AddRow(player, Points(points, player.PlayerKey), false, local, local || player.IsHost ? null : rowKey,
                    armed == rowKey, () => _handler.KickPlayer(clientId));
            }
            if (lobby.AwayPlayers == null) return;
            foreach (var player in lobby.AwayPlayers)
            {
                string rowKey = "away:" + player.PlayerKey;
                string playerKey = player.PlayerKey;
                AddRow(player, Points(points, player.PlayerKey), true, false, rowKey, armed == rowKey,
                    () => _handler.KickAwayPlayer(playerKey));
            }
        }

        private static Dictionary<string, int> PointsByPlayer(LobbySnapshot lobby)
        {
            var points = new Dictionary<string, int>();
            if (lobby.Standings == null) return points;
            foreach (ScoreRowSnapshot row in lobby.Standings)
                if (!string.IsNullOrEmpty(row.PlayerKey)) points[row.PlayerKey] = row.TotalPoints;
            return points;
        }

        private static int Points(Dictionary<string, int> points, string playerKey)
        {
            return playerKey != null && points.TryGetValue(playerKey, out int value) ? value : 0;
        }

        private string BuildKey(LobbySnapshot lobby, string armed, Dictionary<string, int> points)
        {
            var key = new StringBuilder(armed ?? "-");
            key.Append('#').Append(_presentation.LocalClientId);
            foreach (var player in lobby.Players)
                key.Append('|').Append(player.ClientId).Append(player.DisplayName).Append(player.AvatarFace)
                    .Append(player.AvatarColor).Append(player.IsHost).Append(':').Append(Points(points, player.PlayerKey));
            if (lobby.AwayPlayers != null)
                foreach (var player in lobby.AwayPlayers)
                    key.Append("|away:").Append(player.PlayerKey).Append(player.DisplayName).Append(':')
                        .Append(Points(points, player.PlayerKey));
            return key.ToString();
        }

        // kickKey null: no Kick on this row (the host's own row).
        private void AddRow(LobbyPlayer player, int points, bool away, bool local, string kickKey, bool armed,
            System.Action kick)
        {
            var row = Object.Instantiate(_rowTemplate, _rows);
            row.name = "Player " + (kickKey ?? "you");
            row.gameObject.SetActive(true);
            row.onClick = new Button.ButtonClickedEvent();
            // A row is not a button here; only its Kick is.
            row.enabled = false;
            SetLabel(row, "Name", player.DisplayName + (local ? " (You)" : string.Empty));
            SetLabel(row, "Hint", PlayerRowText.Describe(points, player.IsHost, away));
            FitTexts(row);
            SetPart(row, "Host Icon", player.IsHost && !away);
            SetPart(row, "Player Icon", false);
            SetPart(row, "Ready Icon", false);
            SetPart(row, "Waiting Icon", false);
            var avatar = FindPart(row.transform, "Avatar");
            if (avatar != null && avatar.TryGetComponent<AvatarView>(out var view)) view.Render(player.AvatarFace, player.AvatarColor);
            if (kickKey == null) return;

            var button = Object.Instantiate(_kickTemplate, row.transform);
            button.name = "Kick";
            button.gameObject.SetActive(true);
            button.interactable = true;
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => Tap(kickKey, kick));
            if (!button.TryGetComponent<LayoutElement>(out var size)) size = button.gameObject.AddComponent<LayoutElement>();
            size.minWidth = size.preferredWidth = KICK_WIDTH;
            size.minHeight = size.preferredHeight = KICK_HEIGHT;
            size.flexibleWidth = 0f;
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                label.text = PlayerRowText.KickLabel(armed);
                label.fontSize = KICK_LABEL_SIZE;
            }
        }

        private static void FitTexts(Component row)
        {
            var name = FindPart(row.transform, "Name");
            if (name != null && name.TryGetComponent<LayoutElement>(out var nameSize)) nameSize.minWidth = NAME_MIN_WIDTH;
            var hint = FindPart(row.transform, "Hint");
            if (hint == null) return;
            if (!hint.TryGetComponent<LayoutElement>(out var hintSize)) hintSize = hint.gameObject.AddComponent<LayoutElement>();
            hintSize.preferredWidth = hintSize.minWidth = HINT_WIDTH;
            if (hint.TryGetComponent<TMP_Text>(out var hintText))
            {
                hintText.textWrappingMode = TextWrappingModes.Normal;
                hintText.alignment = TextAlignmentOptions.Right;
            }
        }
        #endregion

        #region Kick confirmation
        private void Tap(string rowKey, System.Action kick)
        {
            bool confirmed = _confirm.Tap(rowKey, Time.unscaledTime);
            _rowsKey = null;
            if (confirmed) kick();
            RenderRows(true);
        }
        #endregion

        #region Row parts
        private static Transform FindPart(Transform root, string partName)
        {
            foreach (Transform child in root)
            {
                if (child.name == partName) return child;
                var nested = FindPart(child, partName);
                if (nested != null) return nested;
            }
            return null;
        }

        private static void SetLabel(Component row, string partName, string value)
        {
            var part = FindPart(row.transform, partName);
            if (part == null || !part.TryGetComponent<TMP_Text>(out var label)) return;
            label.text = value;
            part.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        private static void SetPart(Component row, string partName, bool active)
        {
            var part = FindPart(row.transform, partName);
            if (part != null) part.gameObject.SetActive(active);
        }
        #endregion
    }
}
