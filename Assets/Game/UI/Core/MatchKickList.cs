using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Match;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    // Request 15: the host's in-match player list with a kick control, shown on the writing, review and results
    // screens. A row needs two taps within a few seconds, so a stray tap mid-round removes nobody. Plain layout on
    // purpose: a later session restyles it.
    public sealed class MatchKickList
    {
        private const float CONFIRM_SECONDS = 3f;
        private const float SPACING = 8f;

        private readonly List<Transform> _containers = new();
        private IMatchKickListHandler _handler;
        private Button _template;
        private string _rowsKey;
        private string _armedKey;
        private float _armedUntil;

        public void Initialize(IMatchKickListHandler handler, Button template, IEnumerable<Transform> screenContents)
        {
            _handler = handler;
            _template = template;
            foreach (var content in screenContents)
            {
                var container = new GameObject("Match Players", typeof(RectTransform), typeof(VerticalLayoutGroup));
                container.transform.SetParent(content, false);
                var leave = content.Find("Leave Room");
                if (leave != null) container.transform.SetSiblingIndex(leave.GetSiblingIndex());
                var layout = container.GetComponent<VerticalLayoutGroup>();
                layout.spacing = SPACING;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                container.SetActive(false);
                _containers.Add(container.transform);
            }
        }

        #region Rendering
        public void Render(BootstrapPresentation presentation, bool inMatch)
        {
            var lobby = presentation.Lobby;
            bool visible = inMatch && presentation.IsHost && lobby != null && HasOtherPlayers(lobby, presentation.LocalClientId);
            foreach (var container in _containers) container.gameObject.SetActive(visible);
            if (!visible)
            {
                _rowsKey = null;
                return;
            }
            if (_armedKey != null && Time.unscaledTime > _armedUntil) _armedKey = null;
            var key = BuildKey(lobby, presentation.LocalClientId);
            if (key == _rowsKey) return;
            _rowsKey = key;
            foreach (var container in _containers) Rebuild(container, lobby, presentation.LocalClientId);
        }

        private static bool HasOtherPlayers(LobbySnapshot lobby, ulong localClientId)
        {
            foreach (var player in lobby.Players) if (player.ClientId != localClientId) return true;
            return lobby.AwayPlayers != null && lobby.AwayPlayers.Length > 0;
        }

        private string BuildKey(LobbySnapshot lobby, ulong localClientId)
        {
            var key = new StringBuilder(_armedKey ?? "-");
            foreach (var player in lobby.Players)
                if (player.ClientId != localClientId) key.Append('|').Append(player.ClientId).Append(player.DisplayName);
            if (lobby.AwayPlayers != null)
                foreach (var player in lobby.AwayPlayers) key.Append("|away:").Append(player.PlayerKey).Append(player.DisplayName);
            return key.ToString();
        }

        private void Rebuild(Transform container, LobbySnapshot lobby, ulong localClientId)
        {
            foreach (Transform child in container)
            {
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
            foreach (var player in lobby.Players)
            {
                if (player.ClientId == localClientId) continue;
                var rowKey = "id:" + player.ClientId;
                ulong clientId = player.ClientId;
                AddRow(container, rowKey, player, false, () => _handler.KickPlayer(clientId));
            }
            if (lobby.AwayPlayers == null) return;
            foreach (var player in lobby.AwayPlayers)
            {
                var rowKey = "away:" + player.PlayerKey;
                string playerKey = player.PlayerKey;
                AddRow(container, rowKey, player, true, () => _handler.KickAwayPlayer(playerKey));
            }
        }

        private void AddRow(Transform container, string rowKey, LobbyPlayer player, bool away, System.Action kick)
        {
            var row = Object.Instantiate(_template, container);
            row.name = "Kick " + rowKey;
            row.gameObject.SetActive(true);
            bool armed = _armedKey == rowKey;
            string state = away ? "Reconnecting…  ·  " : string.Empty;
            SetLabel(row, "Name", player.DisplayName);
            SetLabel(row, "Hint", state + (armed ? "Tap again to remove" : "Tap to remove"));
            SetPart(row, "Host Icon", false);
            SetPart(row, "Player Icon", false);
            SetPart(row, "Ready Icon", false);
            SetPart(row, "Waiting Icon", false);
            var avatar = FindPart(row.transform, "Avatar");
            if (avatar != null && avatar.TryGetComponent<AvatarView>(out var view)) view.Render(player.AvatarFace, player.AvatarColor);
            row.interactable = true;
            row.onClick.RemoveAllListeners();
            row.onClick.AddListener(() => Tap(rowKey, kick));
        }
        #endregion

        #region Kick confirmation
        private void Tap(string rowKey, System.Action kick)
        {
            bool confirmed = _armedKey == rowKey && Time.unscaledTime <= _armedUntil;
            _rowsKey = null;
            if (confirmed)
            {
                _armedKey = null;
                kick();
                return;
            }
            _armedKey = rowKey;
            _armedUntil = Time.unscaledTime + CONFIRM_SECONDS;
            _handler.OnKickListChanged();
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
