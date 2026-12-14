using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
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
        [SerializeField] private GameObject ReviewPanel;
        [SerializeField] private Text ReviewDetails;
        [SerializeField] private Text ReviewClock;
        [SerializeField] private Text ReviewFeedback;
        [SerializeField] private Transform ReviewAnswerList;
        [SerializeField] private Button ReviewAnswerTemplate;
        [SerializeField] private Text CompletedCategories;
        [SerializeField] private Button ReviewDoneButton;
        [SerializeField] private Button ReviewLeaveButton;
        [SerializeField] private GameObject ResultsPanel;
        [SerializeField] private Text ResultsDetails;
        [SerializeField] private Text ResultsClock;
        [SerializeField] private Text ResultsFeedback;
        [SerializeField] private Text ResultsStandings;
        [SerializeField] private Button ResultsLeaveButton;
        private readonly Dictionary<string, InputField> _answerInputs = new();
        private readonly Dictionary<string, Text> _answerStatuses = new();
        private readonly Dictionary<string, Button> _reviewRows = new();
        private string _answerKey;
        private string _reviewCategoryKey;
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
            if (ReviewLeaveButton != null) ReviewLeaveButton.onClick.AddListener(() => _handler.Leave());
            if (ReviewDoneButton != null) ReviewDoneButton.onClick.AddListener(() =>
            {
                var review = _presentation.Lobby?.Review;
                if (review == null) return;
                var local = review.Participants.FirstOrDefault(participant => participant.ClientId == _presentation.LocalClientId);
                if (local == null) return;
                ReviewDoneButton.interactable = false;
                _handler.SetReviewDone(review.Round, review.CategoryId, !local.Done);
            });
            if (ResultsLeaveButton != null) ResultsLeaveButton.onClick.AddListener(() => _handler.Leave());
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
            bool reviewing = connected && (presentation.Phase == MatchPhase.Review || presentation.Phase == MatchPhase.ReviewComplete) && ReviewPanel != null;
            bool results = connected && (presentation.Phase == MatchPhase.RoundScoreboard || presentation.Phase == MatchPhase.FinalStandings) && ResultsPanel != null;
            WaitingPanel.SetActive(connected && !writing && !reviewing && !results);
            WritingPanel.SetActive(writing);
            if (ReviewPanel != null) ReviewPanel.SetActive(reviewing);
            if (ResultsPanel != null) ResultsPanel.SetActive(results);
            if (writing) RenderWriting();
            if (reviewing) RenderReview();
            if (results) RenderResults();
            ReturnButton.gameObject.SetActive(presentation.ConnectionStatus == ConnectionStatus.Disconnected || presentation.ConnectionStatus == ConnectionStatus.Error);
            string message = presentation.Message;
            if (connected && message == "Writing round started." && !writing)
            {
                if (presentation.Phase == MatchPhase.FinalStandings) message = "Final standings.";
                else if (results) message = "Round results.";
                else if (reviewing) message = "Review in progress.";
            }
            Status.text = presentation.ConnectionStatus + ": " + message;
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
                _settingsJson = _rosterJson = _answerKey = _reviewCategoryKey = null;
                _reviewRows.Clear();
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
            if (ReviewPanel != null && ReviewPanel.activeSelf)
            {
                var review = _presentation.Lobby?.Review;
                ReviewClock.text = review == null ? string.Empty :
                    "Review time: " + Math.Max(0, Math.Ceiling(review.Deadline - serverTime)) + "s";
                if (review != null && serverTime >= review.Deadline)
                {
                    ReviewDoneButton.interactable = false;
                    foreach (var row in _reviewRows.Values) row.interactable = false;
                }
                return;
            }
            if (ResultsPanel != null && ResultsPanel.activeSelf)
            {
                var lobby = _presentation.Lobby;
                ResultsClock.text = lobby?.Phase == MatchPhase.FinalStandings ? string.Empty : lobby == null ?
                    "Waiting for scoreboard…" : "Next round in " + Math.Max(0, Math.Ceiling(lobby.ScoreboardDeadline - serverTime)) + "s";
                return;
            }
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

        private void RenderReview()
        {
            var lobby = _presentation.Lobby;
            var review = lobby?.Review;
            if (review == null || lobby.Settings == null)
            {
                ReviewDetails.text = lobby?.Phase == MatchPhase.ReviewComplete ? "Finalizing round scores…" : "Waiting for review state…";
                ReviewClock.text = string.Empty;
                ReviewFeedback.text = _presentation.Message == "Writing round started." ? string.Empty : _presentation.Message;
                ReviewFeedback.gameObject.SetActive(ReviewFeedback.text.Length > 0);
                ReviewDoneButton.interactable = false;
                ClearRows(ReviewAnswerList, ReviewAnswerTemplate);
                _reviewRows.Clear();
                _reviewCategoryKey = null;
                CompletedCategories.text = lobby?.Settings == null ? string.Empty : FormatCompletedCategories(lobby);
                CompletedCategories.GetComponent<LayoutElement>().preferredHeight = Math.Max(80, CompletedCategories.preferredHeight + 16);
                return;
            }
            int index = Array.FindIndex(lobby.Settings.Categories, category => category.Id == review.CategoryId);
            var current = index >= 0 ? lobby.Settings.Categories[index] : null;
            ReviewDetails.text = "Round " + review.Round + " / " + lobby.Settings.Rounds + "    Letter: " + lobby.Round?.Letter +
                "\nCategory " + (index + 1) + " / " + lobby.Settings.Categories.Length + ": " + (current?.Name ?? review.CategoryId) +
                "\n" + current?.Description + " " + current?.Examples;
            ReviewFeedback.text = _presentation.Message == "Writing round started." ? string.Empty : _presentation.Message;
            ReviewFeedback.gameObject.SetActive(ReviewFeedback.text.Length > 0);
            var local = review.Participants.FirstOrDefault(participant => participant.ClientId == _presentation.LocalClientId);
            bool open = _presentation.ServerTime < review.Deadline;
            ReviewDoneButton.interactable = local != null && open;
            int doneCount = review.Participants.Count(participant => participant.Done);
            ReviewDoneButton.GetComponentInChildren<Text>().text = local == null ? "Review Done — watching" :
                local.Done ? "Unmark Review Done" : "Review Done";
            ReviewDoneButton.GetComponentInChildren<Text>().text += " (" + doneCount + " / " + review.Participants.Length + ")";
            string categoryKey = review.Round + ":" + review.CategoryId;
            if (_reviewCategoryKey != categoryKey)
            {
                _reviewCategoryKey = categoryKey;
                ClearRows(ReviewAnswerList, ReviewAnswerTemplate);
                _reviewRows.Clear();
            }
            CompletedCategories.text = review.Answers.Length == 0 ? "No submitted answers in this category.\n" : string.Empty;
            ulong? previousAuthor = null;
            foreach (ReviewAnswerSnapshot answer in review.Answers.OrderBy(item => item.AuthorClientId))
            {
                if (previousAuthor != answer.AuthorClientId)
                {
                    previousAuthor = answer.AuthorClientId;
                    string headerKey = "author:" + answer.AuthorClientId;
                    if (!_reviewRows.TryGetValue(headerKey, out var header))
                    {
                        header = Instantiate(ReviewAnswerTemplate, ReviewAnswerList);
                        header.name = "ReviewAuthor_" + answer.AuthorClientId;
                        header.gameObject.SetActive(true);
                        _reviewRows.Add(headerKey, header);
                    }
                    header.interactable = false;
                    header.GetComponentInChildren<Text>().text = answer.AuthorDisplayName;
                    header.GetComponent<LayoutElement>().preferredHeight = 40;
                }
                if (!_reviewRows.TryGetValue(answer.AnswerId, out var row))
                {
                    row = Instantiate(ReviewAnswerTemplate, ReviewAnswerList);
                    row.name = "ReviewAnswer_" + answer.AnswerId;
                    row.gameObject.SetActive(true);
                    string answerId = answer.AnswerId;
                    row.onClick.AddListener(() =>
                    {
                        var currentReview = _presentation.Lobby?.Review;
                        var currentAnswer = currentReview?.Answers.FirstOrDefault(item => item.AnswerId == answerId);
                        if (currentReview == null || currentAnswer == null) return;
                        bool voted = currentAnswer.InvalidVoterClientIds.Contains(_presentation.LocalClientId);
                        row.interactable = false;
                        _handler.SetInvalidVote(currentReview.Round, currentReview.CategoryId, answerId, !voted);
                    });
                    _reviewRows.Add(answerId, row);
                }
                bool ownAnswer = answer.AuthorClientId == _presentation.LocalClientId;
                bool votedInvalid = answer.InvalidVoterClientIds.Contains(_presentation.LocalClientId);
                row.interactable = local != null && open && !ownAnswer && answer.EligibleOthers > 0;
                var label = row.GetComponentInChildren<Text>();
                int threshold = (answer.EligibleOthers + 1) / 2;
                int abstentions = answer.EligibleOthers - answer.InvalidVotes;
                label.text = answer.Text + "\n" +
                    (answer.IsValid ? "Valid" : "Invalid") + " — " + answer.InvalidVotes + " / " + threshold +
                    " invalid votes needed; " + abstentions + " abstaining" +
                    (ownAnswer ? " — your answer" : local == null ? " — watching" :
                    answer.EligibleOthers == 0 ? " — no vote available" : votedInvalid ? " — Invalid voted (tap to retract)" : " — Tap to vote Invalid");
                row.GetComponent<LayoutElement>().preferredHeight = Math.Max(92, label.preferredHeight + 20);
            }
            if (lobby.Round?.Participants != null)
                foreach (var participant in lobby.Round.Participants)
                {
                    if (review.Answers.Any(answer => answer.AuthorClientId == participant.ClientId)) continue;
                    string key = "empty:" + participant.ClientId;
                    if (!_reviewRows.TryGetValue(key, out var row))
                    {
                        row = Instantiate(ReviewAnswerTemplate, ReviewAnswerList);
                        row.name = "ReviewNoAnswer_" + participant.ClientId;
                        row.gameObject.SetActive(true);
                        _reviewRows.Add(key, row);
                    }
                    row.interactable = false;
                    var player = lobby.Players.FirstOrDefault(item => item.ClientId == participant.ClientId);
                    row.GetComponentInChildren<Text>().text = (player?.DisplayName ?? "Player " + participant.ClientId) + ": No answer";
                    row.GetComponent<LayoutElement>().preferredHeight = 60;
                }
            CompletedCategories.text += FormatCompletedCategories(lobby);
            CompletedCategories.GetComponent<LayoutElement>().preferredHeight = Math.Max(80, CompletedCategories.preferredHeight + 16);
            RenderClock(_presentation.ServerTime);
        }

        private void RenderResults()
        {
            var lobby = _presentation.Lobby;
            if (lobby == null || lobby.Settings == null)
            {
                ResultsDetails.text = "Waiting for round results…";
                ResultsStandings.text = string.Empty;
                ResultsClock.text = string.Empty;
                return;
            }
            bool final = lobby.Phase == MatchPhase.FinalStandings;
            ResultsDetails.text = final ? "Final standings" : "Round " + lobby.CurrentRound + " / " + lobby.Settings.Rounds + " results";
            ResultsClock.gameObject.SetActive(!final);
            ResultsFeedback.text = _presentation.Message == "Writing round started." ? string.Empty : _presentation.Message;
            ResultsFeedback.gameObject.SetActive(ResultsFeedback.text.Length > 0);
            var lines = new StringBuilder();
            lines.AppendLine("Standings");
            if (lobby.Standings.Length == 0) lines.AppendLine("Waiting for scores…");
            foreach (var scorer in lobby.Standings)
                lines.AppendLine(scorer.Rank + ". " + scorer.DisplayName + " — Round " +
                    scorer.RoundPoints + "   Total " + scorer.TotalPoints);
            lines.AppendLine();
            lines.Append(FormatCompletedCategories(lobby));
            ResultsStandings.text = lines.ToString();
            ResultsStandings.GetComponent<LayoutElement>().preferredHeight = Math.Max(180, ResultsStandings.preferredHeight + 16);
            RenderClock(_presentation.ServerTime);
        }

        private string FormatCompletedCategories(LobbySnapshot lobby)
        {
            if (lobby.CompletedCategories == null || lobby.CompletedCategories.Length == 0) return string.Empty;
            var lines = new StringBuilder();
            lines.AppendLine("Completed categories");
            foreach (var result in lobby.CompletedCategories)
            {
                var category = lobby.Settings.Categories.FirstOrDefault(item => item.Id == result.CategoryId);
                lines.AppendLine(category?.Name ?? result.CategoryId);
                foreach (var award in result.Awards)
                {
                    lines.AppendLine("  " + award.DisplayName + ": " +
                        (string.IsNullOrEmpty(award.SelectedAnswer) ? "No selected answer" : award.SelectedAnswer) +
                        " — " + award.Points + " points");
                    foreach (var decision in result.Decisions.Where(item => item.PlayerKey == award.PlayerKey))
                        lines.AppendLine("    " + decision.Text + " — " + (decision.IsValid ? "Valid" : "Invalid"));
                }
                foreach (var decision in result.Decisions.Where(item => !result.Awards.Any(award => award.PlayerKey == item.PlayerKey)))
                    lines.AppendLine("  " + decision.DisplayName + ": " + decision.Text + " — " +
                        (decision.IsValid ? "Valid" : "Invalid"));
            }
            return lines.ToString();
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


