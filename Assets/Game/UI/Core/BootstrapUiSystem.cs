using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;
using NamePlaceThing.Session;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    public sealed class BootstrapUiSystem : BootstrapView
    {
        private const int MAX_HISTORY_SECTION_LENGTH = 3000;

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
        [SerializeField] private Toggle MaskToggle;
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
        [SerializeField] private Button ResultsHistoryButton;
        [SerializeField] private Button ResultsLeaveButton;
        [SerializeField] private GameObject RoomTools;
        [SerializeField] private GameObject RoomSidebar;
        [SerializeField] private Button ToolsLeaveButton;
        [SerializeField] private Button ChatButton;
        [SerializeField] private Button HistoryButton;
        [SerializeField] private GameObject ChatPanel;
        [SerializeField] private ScrollRect ChatScroll;
        [SerializeField] private Text ChatMessageTemplate;
        [SerializeField] private Text ChatEmpty;
        [SerializeField] private Text ChatError;
        [SerializeField] private InputField ChatInput;
        [SerializeField] private Button ChatSendButton;
        [SerializeField] private Button ChatEarlierButton;
        [SerializeField] private ScrollRect HistoryScroll;
        [SerializeField] private Transform HistoryIndex;
        [SerializeField] private Button HistoryRoundTemplate;
        [SerializeField] private Text HistoryEmpty;
        [SerializeField] private Text HistoryDetails;
        [SerializeField] private Transform HistoryRows;
        [SerializeField] private Text HistorySectionTemplate;
        [SerializeField] private Button HistoryBackButton;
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
        private bool _showChat;
        private bool _showHistory;
        private int _historyRound;
        private float _historyIndexPosition = 1f;
        private ChatMessage[] _displayedMessages;
        private HistoryRoundSummary[] _displayedHistory;
        private HistoryRound _displayedHistoryDetail;
        private readonly Dictionary<long, Text> _chatRows = new();
        private long? _chatAnchorSequence;
        private float _chatAnchorOffset;
        private bool _followLatestChat = true;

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
            ResultsHistoryButton.onClick.AddListener(() =>
            {
                int round = _presentation.Lobby.StandingsRound;
                ToggleSidebar(false, true);
                OpenHistoryRound(round);
            });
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
            ChatButton.onClick.AddListener(() => ToggleSidebar(!_showChat, false));
            HistoryButton.onClick.AddListener(() => ToggleSidebar(false, !_showHistory));
            ToolsLeaveButton.onClick.AddListener(() => _handler.Leave());
            ChatSendButton.onClick.AddListener(() =>
            {
                var message = ChatInput.text;
                ChatInput.SetTextWithoutNotify(string.Empty);
                _handler.SendChat(message);
            });
            ChatEarlierButton.onClick.AddListener(() =>
            {
                if (_presentation.ChatMessages.Length > 0)
                    _handler.LoadEarlierChat(_presentation.ChatMessages[0].Sequence);
            });
            HistoryBackButton.onClick.AddListener(ShowHistoryIndex);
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
            RenderRoomTools(connected);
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
                var settings = presentation.EditableSettings ?? lobby.Settings;
                bool editing = presentation.IsHost && lobby.Phase == MatchPhase.Waiting && presentation.EditableSettings != null;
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
                    MaskToggle.SetIsOnWithoutNotify(settings.MaskVulgarWords);
                    CategoriesInput.SetTextWithoutNotify(string.Join("\n", settings.Categories.Select(c => c.Name + " | " + c.Description + " | " + c.Examples)));
                }
                RoundsInput.interactable = WritingInput.interactable = ReviewInput.interactable = TickSecondsInput.interactable = CategoriesInput.interactable = editing;
                TickToggle.interactable = EditToggle.interactable = MaskToggle.interactable = ApplyButton.interactable = editing;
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
                (local == null ? " — Watching until the next round" : local.Done ? " — Writing Done" : " — Write one answer per line");
            WritingRoster.text = string.Join("\n", lobby.Players.Select(player =>
            {
                var participant = round.Participants.FirstOrDefault(p => p.ClientId == player.ClientId);
                return player.DisplayName + (participant == null ? " — Watching" : participant.Done ? " — Done" : " — Writing");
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
            if (local == null)
            {
                ReviewFeedback.text = "Watching until the next round";
                ReviewFeedback.gameObject.SetActive(true);
            }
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
                ResultsHistoryButton.gameObject.SetActive(false);
                ResultsDetails.text = "Waiting for round results…";
                ResultsStandings.text = string.Empty;
                ResultsClock.text = string.Empty;
                return;
            }
            bool final = lobby.Phase == MatchPhase.FinalStandings;
            ResultsDetails.text = final ? "Final standings" : "Round " + lobby.CurrentRound + " / " + lobby.Settings.Rounds + " results";
            if (!final && LocalParticipant() == null)
                ResultsDetails.text += "\nWatching until the next round";
            ResultsClock.gameObject.SetActive(!final);
            ResultsHistoryButton.gameObject.SetActive(lobby.History.Any(round => round.Round == lobby.StandingsRound));
            ResultsFeedback.text = _presentation.Message == "Writing round started." ? string.Empty : _presentation.Message;
            ResultsFeedback.gameObject.SetActive(ResultsFeedback.text.Length > 0);
            var lines = new StringBuilder();
            lines.AppendLine("Standings");
            if (lobby.Standings.Length == 0) lines.AppendLine("Waiting for scores…");
            foreach (var scorer in lobby.Standings)
                lines.AppendLine(scorer.Rank + ". " + scorer.DisplayName + " — Round " +
                    scorer.RoundPoints + "   Total " + scorer.TotalPoints);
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
                AppendCategoryResult(lines, result);
            }
            return lines.ToString();
        }

        private static void AppendCategoryResult(StringBuilder lines, CategoryScoreSnapshot result)
        {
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

        #region Chat and History
        private void ToggleSidebar(bool showChat, bool showHistory)
        {
            _showChat = showChat;
            _showHistory = showHistory;
            Render(_presentation);
        }

        private void RenderRoomTools(bool connected)
        {
            RoomTools.SetActive(connected);
            if (!connected && _wasConnected)
            {
                _showChat = _showHistory = false;
                _historyRound = 0;
                _historyIndexPosition = 1f;
                _displayedHistory = null;
                RenderHistoryDetail(null);
                _displayedMessages = null;
                _chatAnchorSequence = null;
                _followLatestChat = true;
                ChatInput.SetTextWithoutNotify(string.Empty);
                foreach (var row in _chatRows.Values)
                {
                    row.gameObject.SetActive(false);
                    Destroy(row.gameObject);
                }
                _chatRows.Clear();
            }
            bool sidebarOpen = connected && (_showChat || _showHistory);
            RoomSidebar.SetActive(sidebarOpen);
            ChatPanel.SetActive(_showChat);
            HistoryScroll.gameObject.SetActive(_showHistory);
            HistoryScroll.verticalScrollbar.gameObject.SetActive(_showHistory);
            ChatButton.GetComponentInChildren<Text>().text = _showChat ? "Close Chat" : "Chat";
            HistoryButton.GetComponentInChildren<Text>().text = _showHistory ? "Close History" : "History";
            ResizePhasePanel(WaitingPanel, sidebarOpen);
            ResizePhasePanel(WritingPanel, sidebarOpen);
            ResizePhasePanel(ReviewPanel, sidebarOpen);
            ResizePhasePanel(ResultsPanel, sidebarOpen);
            if (_showChat) RenderChat();
            if (_showHistory) RenderHistory();
        }

        private static void ResizePhasePanel(GameObject panel, bool sidebarOpen)
        {
            if (panel == null) return;
            var rect = (RectTransform)panel.transform;
            var anchor = new Vector2(sidebarOpen ? 0.60f : 1f, 1f);
            if (rect.anchorMax == anchor) return;
            rect.anchorMax = anchor;
            rect.offsetMax = new Vector2(sidebarOpen ? -8f : -16f, -116f);
            rect.offsetMin = new Vector2(16f, 16f);
        }

        private void RenderChat()
        {
            ChatError.text = _presentation.ChatError ?? string.Empty;
            var messages = _presentation.ChatMessages;
            if (_displayedMessages == messages) return;

            if (_displayedMessages != null && _displayedMessages.Length > 0 &&
                (!_chatAnchorSequence.HasValue || _chatRows.ContainsKey(_chatAnchorSequence.Value)))
                CaptureChatAnchor();

            var sequences = new HashSet<long>(messages.Select(message => message.Sequence));
            foreach (long sequence in _chatRows.Keys.Where(sequence => !sequences.Contains(sequence)).ToArray())
            {
                var row = _chatRows[sequence];
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
                _chatRows.Remove(sequence);
            }
            _displayedMessages = messages;
            ChatEmpty.gameObject.SetActive(messages.Length == 0);
            ChatEarlierButton.gameObject.SetActive(messages.Length > 0 && messages[0].Sequence > 1);
            for (int i = 0; i < messages.Length; i++)
            {
                var message = messages[i];
                if (!_chatRows.TryGetValue(message.Sequence, out var row))
                {
                    row = Instantiate(ChatMessageTemplate, ChatScroll.content);
                    row.gameObject.SetActive(true);
                    _chatRows.Add(message.Sequence, row);
                }
                row.transform.SetSiblingIndex(i + 3);
                row.text = message.Author + ": " + message.Text;
            }
            Canvas.ForceUpdateCanvases();
            ChatScroll.StopMovement();
            if (_followLatestChat)
                ChatScroll.verticalNormalizedPosition = 0f;
            else if (_chatAnchorSequence.HasValue && _chatRows.TryGetValue(_chatAnchorSequence.Value, out var anchor))
            {
                float offset = ChatRowTop(anchor) + _chatAnchorOffset;
                float overflow = ChatScroll.content.rect.height - ChatScroll.viewport.rect.height;
                ChatScroll.verticalNormalizedPosition = overflow > 0f ? 1f - Mathf.Clamp01(offset / overflow) : 1f;
            }
        }

        private void CaptureChatAnchor()
        {
            _followLatestChat = ChatScroll.verticalNormalizedPosition <= 0.01f;
            _chatAnchorSequence = null;
            if (_followLatestChat) return;
            float offset = ChatScroll.content.anchoredPosition.y;
            foreach (var message in _displayedMessages)
            {
                var row = _chatRows[message.Sequence];
                float top = ChatRowTop(row);
                if (top + row.rectTransform.rect.height < offset) continue;
                _chatAnchorSequence = message.Sequence;
                _chatAnchorOffset = offset - top;
                break;
            }
        }

        private static float ChatRowTop(Text row)
        {
            var rect = row.rectTransform;
            return -rect.anchoredPosition.y - (1f - rect.pivot.y) * rect.rect.height;
        }

        private void OpenHistoryRound(int round)
        {
            _historyIndexPosition = HistoryScroll.verticalNormalizedPosition;
            _historyRound = round;
            _handler.LoadHistoryRound(round);
            Canvas.ForceUpdateCanvases();
            HistoryScroll.StopMovement();
            HistoryScroll.verticalNormalizedPosition = 1f;
        }

        private void ShowHistoryIndex()
        {
            _historyRound = 0;
            RenderHistory();
            Canvas.ForceUpdateCanvases();
            HistoryScroll.StopMovement();
            HistoryScroll.verticalNormalizedPosition = _historyIndexPosition;
        }

        private void RenderHistory()
        {
            bool showDetail = _historyRound > 0;
            HistoryIndex.gameObject.SetActive(!showDetail);
            HistoryBackButton.gameObject.SetActive(showDetail);
            if (!showDetail)
            {
                HistoryDetails.gameObject.SetActive(false);
                HistoryRows.gameObject.SetActive(false);
                RenderHistoryIndex(_presentation.Lobby?.History);
                return;
            }

            string text = null;
            HistoryRound detail = null;
            if (_presentation.SelectedHistoryRound != _historyRound || _presentation.HistoryLoading)
                text = "Loading round " + _historyRound + "…";
            else if (!string.IsNullOrEmpty(_presentation.HistoryError))
                text = _presentation.HistoryError;
            else if (_presentation.HistoryDetail == null)
                text = "Round details are unavailable.";
            else
                detail = _presentation.HistoryDetail;
            HistoryDetails.gameObject.SetActive(detail == null);
            HistoryRows.gameObject.SetActive(detail != null);
            if (HistoryDetails.text != text) HistoryDetails.text = text;
            RenderHistoryDetail(detail);
        }

        private void RenderHistoryIndex(HistoryRoundSummary[] index)
        {
            index ??= Array.Empty<HistoryRoundSummary>();
            if (_displayedHistory != null && _displayedHistory.SequenceEqual(index)) return;
            _displayedHistory = index;
            foreach (Transform child in HistoryIndex)
            {
                if (child == HistoryEmpty.transform || child == HistoryRoundTemplate.transform) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            HistoryEmpty.gameObject.SetActive(index.Length == 0);
            foreach (var round in index)
            {
                var button = Instantiate(HistoryRoundTemplate, HistoryIndex);
                button.GetComponentInChildren<Text>().text = "Round " + round.Round + " — Letter " + round.Letter;
                button.onClick.AddListener(() => OpenHistoryRound(round.Round));
                button.gameObject.SetActive(true);
            }
        }

        private void RenderHistoryDetail(HistoryRound detail)
        {
            if (_displayedHistoryDetail == detail) return;
            _displayedHistoryDetail = detail;
            foreach (Transform child in HistoryRows)
            {
                if (child == HistorySectionTemplate.transform) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (detail == null) return;

            AddHistorySection("Round " + detail.Summary.Round + " — Letter " + detail.Summary.Letter);
            var lines = new StringBuilder();
            foreach (var category in detail.Categories)
            {
                lines.Clear();
                lines.AppendLine(category.Label);
                AppendCategoryResult(lines, category.Result);
                AddHistorySection(lines.ToString());
            }
            lines.Clear();
            lines.AppendLine("Standings after this round");
            foreach (var player in detail.Standings)
                lines.AppendLine(player.Rank + ". " + player.DisplayName + " — " + player.RoundPoints + " this round, " + player.TotalPoints + " total");
            AddHistorySection(lines.ToString());
        }

        private void AddHistorySection(string text)
        {
            int offset = 0;
            while (offset < text.Length)
            {
                int length = Math.Min(MAX_HISTORY_SECTION_LENGTH, text.Length - offset);
                if (offset + length < text.Length)
                {
                    int lineBreak = text.LastIndexOf('\n', offset + length - 1, length);
                    if (lineBreak >= offset) length = lineBreak - offset + 1;
                    else if (char.IsHighSurrogate(text[offset + length - 1])) length--;
                }
                var section = Instantiate(HistorySectionTemplate, HistoryRows);
                section.text = text.Substring(offset, length);
                section.gameObject.SetActive(true);
                offset += length;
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
            var settings = _presentation.EditableSettings;
            if (settings == null) return;
            var existing = settings.Categories;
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
            _handler.UpdateSettings(new LobbySettings { MaximumPlayers = settings.MaximumPlayers, Rounds = rounds,
                WritingSeconds = writing, ReviewSeconds = review, TickTickSeconds = tick, TickTickEnabled = TickToggle.isOn,
                EditAfterDone = EditToggle.isOn, MaskVulgarWords = MaskToggle.isOn, Categories = categories });
        }
        #endregion
    }
}


