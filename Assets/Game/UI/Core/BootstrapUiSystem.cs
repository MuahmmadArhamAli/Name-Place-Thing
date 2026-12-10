using System;
using System.Linq;
using System.Collections.Generic;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Match;
using NamePlaceThing.Session;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    public sealed class BootstrapUiSystem : BootstrapView
    {
        [SerializeField] private GameObject EntryPanel;
        [SerializeField] private GameObject WaitingPanel;
        [SerializeField] private Text Status;
        [SerializeField] private InputField RoomNameInput;
        [SerializeField] private InputField CapacityInput;
        [SerializeField] private InputField JoinCodeInput;
        [SerializeField] private Button HostButton;
        [SerializeField] private Button PrivateHostButton;
        [SerializeField] private Button JoinButton;
        [SerializeField] private Button RefreshButton;
        [SerializeField] private Button ReturnButton;
        [SerializeField] private Transform RoomList;
        [SerializeField] private Button RoomTemplate;
        [SerializeField] private Text EmptyRooms;
        [SerializeField] private Text SessionDetails;
        [SerializeField] private Text PhaseDetails;
        [SerializeField] private Text SettingsDetails;
        [SerializeField] private Transform Roster;
        [SerializeField] private Button PlayerTemplate;
        [SerializeField] private InputField RoundsInput;
        [SerializeField] private InputField WritingInput;
        [SerializeField] private InputField ReviewInput;
        [SerializeField] private InputField TickSecondsInput;
        [SerializeField] private Toggle TickToggle;
        [SerializeField] private Toggle EditToggle;
        [SerializeField] private InputField CategoriesInput;
        [SerializeField] private Button ApplyButton;
        [SerializeField] private Button ReadyButton;
        [SerializeField] private Button StartButton;
        [SerializeField] private Button RetryButton;
        [SerializeField] private Button LeaveButton;
        [SerializeField] private GameObject WritingPanel;
        [SerializeField] private Text WritingDetails;
        [SerializeField] private Text WritingClock;
        [SerializeField] private Text WritingRoster;
        [SerializeField] private Text WritingFeedback;
        [SerializeField] private Transform AnswerList;
        [SerializeField] private InputField AnswerTemplate;
        [SerializeField] private Button DoneButton;
        [SerializeField] private Button VoteButton;
        [SerializeField] private Button RetryDraftsButton;
        [SerializeField] private Button WritingLeaveButton;
        private readonly Dictionary<string, InputField> _answerInputs = new();
        private readonly Dictionary<string, Text> _answerStatuses = new();
        private string _answerKey;
        private IBootstrapHandler _handler;
        private BootstrapPresentation _presentation;
        private string _settingsJson;
        private string _roomsJson;
        private string _rosterJson;
        private bool _wasConnected;

        public override void Initialize(IBootstrapHandler handler)
        {
            _handler = handler;
            ResolveSettingsDetails();
            DoneButton.onClick.AddListener(() =>
            {
                var local = LocalParticipant();
                if (local == null) return;
                WritingFeedback.text = local.Done ? "Requesting Unmark…" : "Saving drafts before Writing Done…";
                _handler.SetWritingDone(!local.Done);
            });
            VoteButton.onClick.AddListener(() =>
            {
                var local = LocalParticipant();
                if (local != null) _handler.SetEndVote(!local.EndVote);
            });
            RetryDraftsButton.onClick.AddListener(() =>
            {
                foreach (var draft in _presentation.Drafts) _handler.RetryAnswer(draft.CategoryId);
                WritingFeedback.text = "Retrying draft saves…";
            });
            WritingLeaveButton.onClick.AddListener(() => _handler.Leave());
            HostButton.onClick.AddListener(() => Host(false));
            PrivateHostButton.onClick.AddListener(() => Host(true));
            JoinButton.onClick.AddListener(() => _handler.Join(JoinCodeInput.text.Trim()));
            RefreshButton.onClick.AddListener(() => _handler.RefreshRooms());
            ReturnButton.onClick.AddListener(() => _handler.Leave());
            ApplyButton.onClick.AddListener(ApplySettings);
            ReadyButton.onClick.AddListener(ToggleReady);
            StartButton.onClick.AddListener(() => _handler.StartMatch());
            RetryButton.onClick.AddListener(() => _handler.RetryPublication());
            LeaveButton.onClick.AddListener(() => _handler.Leave());
        }

        #region Presentation
        public override void Render(BootstrapPresentation presentation)
        {
            _presentation = presentation;
            bool connected = presentation.ConnectionStatus == ConnectionStatus.Connected;
            bool busy = presentation.ConnectionStatus == ConnectionStatus.Connecting || presentation.ConnectionStatus == ConnectionStatus.Leaving;
            EntryPanel.SetActive(!connected);
            bool writing = connected && (presentation.Phase == MatchPhase.Ongoing || presentation.Phase == MatchPhase.WritingLocked);
            WaitingPanel.SetActive(connected && !writing);
            WritingPanel.SetActive(writing);
            if (writing) RenderWriting();
            ReturnButton.gameObject.SetActive(presentation.ConnectionStatus == ConnectionStatus.Disconnected || presentation.ConnectionStatus == ConnectionStatus.Error);
            Status.text = presentation.ConnectionStatus + ": " + presentation.Message;
            Status.color = presentation.ConnectionStatus == ConnectionStatus.Error || presentation.ConnectionStatus == ConnectionStatus.Disconnected
                ? new Color(1f, 0.65f, 0.5f) : Color.white;
            HostButton.interactable = PrivateHostButton.interactable = JoinButton.interactable = !busy;
            RoomNameInput.interactable = CapacityInput.interactable = JoinCodeInput.interactable = !busy;
            RefreshButton.interactable = !busy && !presentation.RoomsLoading;
            RenderRooms(presentation, busy);
            if (connected && presentation.Lobby != null && presentation.Lobby.Settings != null)
            {
                var lobby = presentation.Lobby;
                var settings = lobby.Settings;
                bool editing = presentation.IsHost && lobby.Phase == MatchPhase.Waiting;
                var settingsDescription = presentation.IsHost
                    ? "Room settings - host edits while Waiting; Apply clears Ready"
                    : "Room settings - set by the host (read only)";
                if (SettingsDetails != null) SettingsDetails.text = settingsDescription;
                ApplyButton.gameObject.SetActive(presentation.IsHost);
                SessionDetails.text = (presentation.IsHost ? "Host" : "Player") + " | " + (presentation.IsPrivate ? "Private" : "Public") +
                    " | " + lobby.Players.Length + "/" + presentation.MaximumPlayers + " players | Code: " + presentation.JoinCode;
                PhaseDetails.text = lobby.Phase == MatchPhase.Ongoing ? "Ongoing — Round " + lobby.CurrentRound + " (observation only)" : "Waiting — every player must be Ready before Start.";
                if (SettingsDetails == null) PhaseDetails.text += "\n" + settingsDescription;
                string json = JsonUtility.ToJson(settings);
                if (_settingsJson != json)
                {
                    _settingsJson = json;
                    RoundsInput.SetTextWithoutNotify(settings.Rounds.ToString());
                    WritingInput.SetTextWithoutNotify(settings.WritingSeconds.ToString());
                    ReviewInput.SetTextWithoutNotify(settings.ReviewSeconds.ToString());
                    TickSecondsInput.SetTextWithoutNotify(settings.TickTickSeconds.ToString());
                    TickToggle.SetIsOnWithoutNotify(settings.TickTickEnabled);
                    EditToggle.SetIsOnWithoutNotify(settings.EditAfterDone);
                    CategoriesInput.SetTextWithoutNotify(string.Join("\n", settings.Categories.Select(c => c.Name + " | " + c.Description + " | " + c.Examples)));
                }
                RoundsInput.interactable = WritingInput.interactable = ReviewInput.interactable = TickSecondsInput.interactable = CategoriesInput.interactable = editing;
                TickToggle.interactable = EditToggle.interactable = ApplyButton.interactable = editing;
                StartButton.gameObject.SetActive(presentation.IsHost);
                StartButton.interactable = lobby.CanStart;
                var local = lobby.Players.FirstOrDefault(p => p.ClientId == presentation.LocalClientId);
                ReadyButton.interactable = local != null && lobby.Phase == MatchPhase.Waiting;
                ReadyButton.GetComponentInChildren<Text>().text = local != null && local.IsReady ? "Unready" : "Ready";
                RenderRoster(presentation);
            }
            if (!connected && _wasConnected)
            {
                _settingsJson = _rosterJson = _answerKey = null;
                JoinCodeInput.SetTextWithoutNotify(string.Empty);
                CategoriesInput.SetTextWithoutNotify(string.Empty);
                SessionDetails.text = PhaseDetails.text = string.Empty;
                ClearRows(Roster, PlayerTemplate);
            }
            _wasConnected = connected;
            LeaveButton.interactable = !busy;
            RetryButton.gameObject.SetActive(connected && presentation.IsHost && presentation.PublicationFailed);
        }

        public override void RenderClock(double serverTime)
        {
            var round = _presentation.Lobby?.Round;
            if (round == null || !WritingPanel.activeSelf) return;
            if (round.Stage == WritingStage.Locked)
                WritingClock.text = "Writing locked — review follows";
            else if (!round.HasDeadline)
                WritingClock.text = "Waiting for first Done";
            else
            {
                string caption = round.Stage == WritingStage.TickTick ? "Tick-tick" : "Normal writing time";
                WritingClock.text = caption + ": " + Math.Max(0, Math.Ceiling(round.Deadline - serverTime)) + "s";
            }
        }

        private RoundParticipant LocalParticipant()
        {
            return _presentation.Lobby?.Round?.Participants.FirstOrDefault(p => p.ClientId == _presentation.LocalClientId);
        }

        private void RenderWriting()
        {
            var lobby = _presentation.Lobby;
            var round = lobby?.Round;
            if (round == null || lobby.Settings == null)
            {
                WritingDetails.text = "Waiting for round state…";
                DoneButton.interactable = VoteButton.interactable = RetryDraftsButton.interactable = false;
                return;
            }
            var local = LocalParticipant();
            bool open = round.Stage != WritingStage.Locked && lobby.Phase == MatchPhase.Ongoing;
            WritingDetails.text = "Round " + round.Number + " / " + lobby.Settings.Rounds + "    Letter: " + round.Letter +
                "\n" + (lobby.Settings.TickTickEnabled ? "Tick-tick mode" : "Basic mode") +
                (local == null ? " — Join next round" : local.Done ? " — Writing Done" : " — Write one answer per line");
            WritingRoster.text = string.Join("\n", lobby.Players.Select(player =>
            {
                var participant = round.Participants.FirstOrDefault(p => p.ClientId == player.ClientId);
                return player.DisplayName + (participant == null ? " — Join next round" : participant.Done ? " — Done" : " — Writing");
            }));
            if (local == null)
                WritingRoster.text += "\nCategories: " + string.Join(", ", lobby.Settings.Categories.Select(c => c.Name));
            WritingRoster.GetComponent<LayoutElement>().preferredHeight = Math.Max(60, (lobby.Players.Length + (local == null ? 2 : 0)) * 26);
            string key = round.Number + ":" + (local != null) + ":" + string.Join(";", lobby.Settings.Categories.Select(c => c.Id));
            if (_answerKey != key)
            {
                _answerKey = key;
                foreach (Transform child in AnswerList)
                    if (child != AnswerTemplate.transform)
                    {
                        child.gameObject.SetActive(false);
                        Destroy(child.gameObject);
                    }
                _answerInputs.Clear();
                _answerStatuses.Clear();
                if (local != null)
                {
                    foreach (var category in lobby.Settings.Categories)
                    {
                        var input = Instantiate(AnswerTemplate, AnswerList);
                        input.name = "Answer_" + category.Id;
                        input.gameObject.SetActive(true);
                        input.characterLimit = 0;
                        input.lineType = InputField.LineType.MultiLineNewline;
                        var caption = input.transform.Find("Category").GetComponent<Text>();
                        caption.text = category.Name + "\n" + category.Description + " " + category.Examples;
                        var status = input.transform.Find("DraftStatus").GetComponent<Text>();
                        string categoryId = category.Id;
                        input.onValueChanged.AddListener(value => _handler.EditAnswer(categoryId, value));
                        _answerInputs.Add(categoryId, input);
                        _answerStatuses.Add(categoryId, status);
                    }
                }
            }
            foreach (var pair in _answerInputs)
            {
                var draft = _presentation.Drafts.FirstOrDefault(d => d.CategoryId == pair.Key);
                // Timer and acknowledgement renders must never reset an active caret or selection.
                if (pair.Value.text != (draft.Text ?? string.Empty)) pair.Value.SetTextWithoutNotify(draft.Text ?? string.Empty);
                pair.Value.interactable = open && local != null && !local.Done && draft.CanEdit;
                _answerStatuses[pair.Key].text = draft.Status ?? "Waiting for draft state";
            }
            DoneButton.gameObject.SetActive(local != null);
            DoneButton.GetComponentInChildren<Text>().text = local != null && local.Done ? "Unmark Writing Done" : "Writing Done";
            bool trigger = round.HasTrigger && round.TriggerClientId == _presentation.LocalClientId;
            DoneButton.interactable = open && local != null && (!local.Done || (lobby.Settings.EditAfterDone && !trigger));
            bool voting = open && local != null && (round.Stage == WritingStage.WaitingForDone || round.Stage == WritingStage.TickTick);
            VoteButton.gameObject.SetActive(voting);
            VoteButton.interactable = voting;
            VoteButton.GetComponentInChildren<Text>().text = "End vote: " + (local != null && local.EndVote ? "YES (retract)" : "NO (vote yes)") +
                " — " + round.YesVotes + " / " + round.VoteThreshold + " required";
            RetryDraftsButton.gameObject.SetActive(local != null && open && !local.Done);
            RetryDraftsButton.interactable = open && local != null && !local.Done;
            WritingFeedback.text = _presentation.Message;
            RenderClock(_presentation.ServerTime);
        }

        private void ResolveSettingsDetails()
        {
            if (SettingsDetails != null) return;
            // Older loaded scenes (including MPPM clones) predate this serialized binding.
            // Search only this view's owned room panel, including its inactive content.
            foreach (var label in WaitingPanel.GetComponentsInChildren<Text>(true))
            {
                if (label.name != "SettingsDetails" &&
                    !label.text.StartsWith("Room settings", StringComparison.Ordinal)) continue;
                SettingsDetails = label;
                return;
            }
            // Render keeps the role explanation visible in PhaseDetails if the label is absent.
        }

        private void RenderRooms(BootstrapPresentation presentation, bool busy)
        {
            string key = busy + ":" + presentation.RoomsLoading + ":" + string.Join(";", presentation.Rooms.Select(r => r.Id + r.Name + r.PlayerCount + r.MaximumPlayers + r.IsOngoing + r.CurrentRound + r.IsJoinable));
            EmptyRooms.text = presentation.RoomsLoading ? "Refreshing public rooms…" : presentation.Rooms.Length == 0 ? "No public rooms. Host one or Refresh." : string.Empty;
            if (key == _roomsJson) return;
            _roomsJson = key;
            ClearRows(RoomList, RoomTemplate);
            foreach (var room in presentation.Rooms)
            {
                var row = Instantiate(RoomTemplate, RoomList);
                row.gameObject.SetActive(true);
                row.GetComponentInChildren<Text>().text = room.Name + " | " + room.PlayerCount + "/" + room.MaximumPlayers + " | " + (room.IsOngoing ? "Ongoing — Round " + room.CurrentRound : "Waiting");
                row.interactable = !busy && room.IsJoinable;
                string id = room.Id;
                row.onClick.AddListener(() => _handler.JoinRoom(id));
            }
        }

        private void RenderRoster(BootstrapPresentation presentation)
        {
            var lobby = presentation.Lobby;
            string key = presentation.IsHost + ":" + string.Join(";", lobby.Players.Select(p => p.ClientId + p.DisplayName + p.IsReady + p.IsHost));
            if (key == _rosterJson) return;
            _rosterJson = key;
            ClearRows(Roster, PlayerTemplate);
            foreach (var player in lobby.Players)
            {
                var row = Instantiate(PlayerTemplate, Roster);
                row.gameObject.SetActive(true);
                bool canKick = presentation.IsHost && !player.IsHost;
                row.GetComponentInChildren<Text>().text = player.DisplayName + (player.IsHost ? " (host)" : "") + (player.IsReady ? " — Ready" : " — Not Ready") + (canKick ? "  [Kick]" : "");
                row.interactable = canKick;
                ulong id = player.ClientId;
                row.onClick.AddListener(() => _handler.Kick(id));
            }
        }

        private void ClearRows(Transform parent, Button template)
        {
            foreach (Transform child in parent)
            {
                if (child != template.transform) Destroy(child.gameObject);
            }
        }
        #endregion

        #region Player Intent
        private void Host(bool isPrivate)
        {
            if (!int.TryParse(CapacityInput.text, out int capacity)) { Status.text = "Player cap must be a whole number from 2 to 20."; return; }
            _handler.Host(RoomNameInput.text.Trim(), isPrivate, capacity);
        }

        private void ToggleReady()
        {
            var local = _presentation.Lobby.Players.FirstOrDefault(p => p.ClientId == _presentation.LocalClientId);
            if (local != null) _handler.SetReady(!local.IsReady);
        }

        private void ApplySettings()
        {
            if (!int.TryParse(RoundsInput.text, out int rounds) || !int.TryParse(WritingInput.text, out int writing) ||
                !int.TryParse(ReviewInput.text, out int review) || !int.TryParse(TickSecondsInput.text, out int tick))
            { Status.text = "Rounds and timers must be whole numbers."; return; }
            var lines = CategoriesInput.text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var existing = _presentation.Lobby.Settings.Categories;
            var names = lines.Select(line => line.Split('|')[0].Trim()).ToArray();
            var usedIds = new System.Collections.Generic.HashSet<string>();
            var categories = lines.Select((line, index) =>
            {
                var parts = line.Split('|');
                var previous = existing.FirstOrDefault(c => string.Equals(c.Name, names[index], StringComparison.OrdinalIgnoreCase) && !usedIds.Contains(c.Id));
                if (previous == null && index < existing.Length && !usedIds.Contains(existing[index].Id) &&
                    !names.Any(name => string.Equals(name, existing[index].Name, StringComparison.OrdinalIgnoreCase))) previous = existing[index];
                string id = previous == null ? string.Empty : previous.Id;
                if (previous != null) usedIds.Add(id);
                return new CategorySettings { Id = id, Name = names[index], Description = parts.Length > 1 ? parts[1].Trim() : "", Examples = parts.Length > 2 ? parts[2].Trim() : "" };
            }).ToArray();
            _handler.UpdateSettings(new LobbySettings { MaximumPlayers = _presentation.Lobby.Settings.MaximumPlayers, Rounds = rounds,
                WritingSeconds = writing, ReviewSeconds = review, TickTickSeconds = tick, TickTickEnabled = TickToggle.isOn,
                EditAfterDone = EditToggle.isOn, Categories = categories });
        }
        #endregion
    }
}


