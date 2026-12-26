using System.Collections.Generic;
using NamePlaceThing.Session;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 B: the public room list. Each room keeps its row while it stays listed, so an automatic refresh only
    /// changes the words that differ: no clearing, no rebuild, no flash. Only rooms that just appeared pop in.
    /// </summary>
    internal sealed class RoomListView
    {
        private readonly Dictionary<string, Button> _rows = new();
        private readonly Dictionary<string, RoomSummary> _shown = new();
        private readonly HashSet<string> _listed = new();
        private readonly List<string> _gone = new();
        private readonly List<RectTransform> _arrived = new();
        private IRoomListHandler _handler;
        private BootstrapUiMotion _motion;
        private Transform _list;
        private Button _template;
        private bool _busy;

        public void Initialize(IRoomListHandler handler, BootstrapUiMotion motion, Transform list, Button template)
        {
            _handler = handler;
            _motion = motion;
            _list = list;
            _template = template;
        }

        #region Rows
        public void Render(RoomSummary[] rooms, bool busy)
        {
            bool busyChanged = busy != _busy;
            _busy = busy;
            RemoveUnlisted(rooms);
            _arrived.Clear();
            for (int i = 0; i < rooms.Length; i++)
            {
                var room = rooms[i];
                bool known = _rows.TryGetValue(room.Id, out var row);
                if (!known)
                {
                    row = CreateRow(room.Id);
                    _arrived.Add((RectTransform)row.transform);
                }
                bool changed = !known || busyChanged || !_shown[room.Id].Equals(room);
                if (changed) Fill(row, room);
                _shown[room.Id] = room;
                // Rows follow the hidden template in the list's order.
                int index = _template.transform.GetSiblingIndex() + 1 + i;
                if (row.transform.GetSiblingIndex() != index) row.transform.SetSiblingIndex(index);
            }
            if (_arrived.Count > 0 && _list.gameObject.activeInHierarchy) _motion.PopIn(_arrived);
        }

        public void Clear()
        {
            foreach (var row in _rows.Values) Release(row);
            _rows.Clear();
            _shown.Clear();
        }

        private void RemoveUnlisted(RoomSummary[] rooms)
        {
            _listed.Clear();
            foreach (var room in rooms) _listed.Add(room.Id);
            _gone.Clear();
            foreach (var id in _rows.Keys)
                if (!_listed.Contains(id)) _gone.Add(id);
            foreach (var id in _gone)
            {
                Release(_rows[id]);
                _rows.Remove(id);
                _shown.Remove(id);
            }
        }

        private Button CreateRow(string roomId)
        {
            var row = Object.Instantiate(_template, _list);
            row.name = "Room " + roomId;
            row.gameObject.SetActive(true);
            row.onClick.AddListener(() => _handler.JoinListedRoom(roomId));
            _rows.Add(roomId, row);
            return row;
        }

        private static void Release(Button row)
        {
            row.onClick.RemoveAllListeners();
            // Destroy waits for the end of the frame, so hide the row from this frame's layout.
            row.gameObject.SetActive(false);
            Object.Destroy(row.gameObject);
        }

        private void Fill(Button row, RoomSummary room)
        {
            SetLabel(row.transform, "Name", room.Name);
            SetLabel(row.transform, "Players", room.PlayerCount + "/" + room.MaximumPlayers);
            SetLabel(row.transform, "State", StateWording(room));
            bool interactable = !_busy && room.IsJoinable;
            if (row.interactable != interactable) row.interactable = interactable;
        }

        private static string StateWording(RoomSummary room)
        {
            if (room.IsFinished) return "Finished";
            if (!room.IsJoinable) return room.PlayerCount >= room.MaximumPlayers ? "Full" : "Closed";
            return room.IsOngoing ? "Round " + room.CurrentRound : "Open";
        }

        private static void SetLabel(Transform row, string partName, string value)
        {
            var part = FindPart(row, partName);
            if (part == null) return;
            var label = part.GetComponent<TMP_Text>();
            if (label == null) return;

            string text = value ?? string.Empty;
            if (label.text != text) label.text = text;
            bool visible = text.Length > 0;
            if (part.gameObject.activeSelf != visible) part.gameObject.SetActive(visible);
        }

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
        #endregion
    }
}
