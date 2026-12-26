using System;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using NamePlaceThing.Answers;
using NamePlaceThing.Audio;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;
using NamePlaceThing.Session;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace NamePlaceThing.UI
{
    public sealed class BootstrapUiSystem : BootstrapView, ITabPagerHandler, IProfilePageHandler, IPlayersPanelHandler,
        ISettingsFormHandler, IChipListHandler, IRoundIntroMotionHandler
    {
        private const int MAX_HISTORY_SECTION_LENGTH = 3000;
        // Request 15 group C: the thinner tab bar lifts its selected icon less.
        private const float TAB_ICON_LIFT = 4f;
        private const float TAB_ICON_SELECTED_SCALE = 1.12f;
        private const float CAPACITY_POP_SCALE = 1.15f;
        private const float DONE_STAMP_SCALE = 1.1f;
        private const float CLOCK_POP_SCALE = 1.15f;
        private const float VOTE_POP_SCALE = 1.25f;
        private const float READY_POP_SCALE = 1.6f;
        private const int CLOCK_URGENT_SECONDS = 10;
        private const int PAGE_GAME = 0;
        private const int PAGE_CHAT = 1;
        private const int PAGE_HISTORY = 2;
        private const int MINIMUM_PLAYERS = 2;
        private const int MAXIMUM_PLAYERS = 20;
        // Request 15: settings apply without a Save button, this long after the host's last change.
        private const float SETTINGS_APPLY_DELAY = 0.6f;
        // Request 15 group C: the room list refreshes when it opens and this often while it stays open.
        private const float ROOM_REFRESH_SECONDS = 8f;
        private const int ENTRY_PAGE_HOST = 0;
        private const int ENTRY_PAGE_JOIN = 1;
        // The scoreboard's countdown length (MatchSystem.SCOREBOARD_SECONDS), for the results clock's sweep.
        private const double SCOREBOARD_SECONDS = 15;
        // Request 15 group D: countdown beeps are about a second apart; closer ones are the clock settling.
        private const float MIN_COUNTDOWN_BEEP_GAP = 0.5f;

        [SerializeField] private PortraitSafeArea SafeArea;
        // Request 15 group B: lifts this content (the page track) above an open phone keyboard.
        [SerializeField] private KeyboardLift KeyboardLift;
        [SerializeField] private RectTransform KeyboardLiftContent;
        [SerializeField] private GameObject EntryPanel;
        [SerializeField] private GameObject MainMenu;
        [SerializeField] private GameObject[] EntrySubpages;
        [SerializeField] private ProfilePage ProfilePage;
        [SerializeField] private Button HostMenuButton;
        // Request 15 group C: the one Join button; it opens the room list, which also joins by code.
        [SerializeField] private Button FindMenuButton;
        [SerializeField] private GameObject LoadingPanel;
        [SerializeField] private RectTransform LoadingSpinner;
        [SerializeField] private TMP_Text LoadingCaption;
        [SerializeField] private GameObject WaitingPanel;
        [SerializeField] private TMP_Text Status;
        [SerializeField] private GameObject StatusBanner;
        [SerializeField] private TMP_InputField RoomNameInput;
        [SerializeField] private Slider CapacitySlider;
        [SerializeField] private TMP_Text CapacityValue;
        [SerializeField] private TMP_InputField JoinCodeInput;
        [SerializeField] private Button HostButton;
        [SerializeField] private Button PrivateHostButton;
        [SerializeField] private Button JoinButton;
        [SerializeField] private Button RefreshButton;
        [SerializeField] private Button ReturnButton;
        [SerializeField] private Transform RoomList;
        [SerializeField] private Button RoomTemplate;
        [SerializeField] private TMP_Text EmptyRooms;
        [SerializeField] private TMP_Text SessionDetails;
        [SerializeField] private TMP_Text RoomPrivacyLabel;
        [SerializeField] private TMP_Text RoomPlayersLabel;
        [SerializeField] private TMP_Text RoomCodeBadge;
        [SerializeField] private GameObject TabBar;
        [SerializeField] private TMP_Text PhaseDetails;
        [SerializeField] private TMP_Text SettingsDetails;
        [SerializeField] private Transform Roster;
        [SerializeField] private Button PlayerTemplate;
        // Request 15 group C: settings are chosen on the host screen and changed in the waiting room.
        [SerializeField] private SettingsForm HostSettingsForm;
        [SerializeField] private SettingsForm RoomSettingsForm;
        [SerializeField] private Button ReadyButton;
        [SerializeField] private Button StartButton;
        [SerializeField] private Button RetryButton;
        [SerializeField] private Button LeaveButton;
        [SerializeField] private GameObject WritingPanel;
        [SerializeField] private Image RoundLetterTile;
        [SerializeField] private Image RoundLetter;
        [SerializeField] private Sprite[] RoundLetters;
        [SerializeField] private TMP_Text WritingDetails;
        [SerializeField] private TimerView WritingTimer;
        [SerializeField] private TMP_Text WritingRoster;
        [SerializeField] private TMP_Text WritingFeedback;
        [SerializeField] private Transform AnswerList;
        [SerializeField] private RectTransform AnswerTemplate;
        [SerializeField] private Button DoneButton;
        [SerializeField] private Button VoteButton;
        [SerializeField] private Button RetryDraftsButton;
        [SerializeField] private Button WritingLeaveButton;
        [SerializeField] private GameObject ReviewPanel;
        [SerializeField] private TMP_Text ReviewDetails;
        [SerializeField] private TimerView ReviewTimer;
        [SerializeField] private TMP_Text ReviewFeedback;
        [SerializeField] private Transform ReviewAnswerList;
        [SerializeField] private Button ReviewAnswerTemplate;
        [SerializeField] private TMP_Text CompletedCategories;
        [SerializeField] private Button ReviewDoneButton;
        [SerializeField] private Button ReviewLeaveButton;
        [SerializeField] private GameObject ResultsPanel;
        [SerializeField] private TMP_Text ResultsDetails;
        [SerializeField] private TimerView ResultsTimer;
        [SerializeField] private TMP_Text ResultsFeedback;
        [SerializeField] private TMP_Text ResultsStandings;
        [SerializeField] private RectTransform ScoreRowTemplate;
        private string _scoreRowsKey;
        [SerializeField] private Button ResultsHistoryButton;
        [SerializeField] private Button ResultsLeaveButton;
        [SerializeField] private GameObject RoomTools;
        [SerializeField] private TabPager Pager;
        [SerializeField] private Button PhaseButton;
        [SerializeField] private Button ToolsLeaveButton;
        [SerializeField] private Button ChatButton;
        [SerializeField] private Button HistoryButton;
        [SerializeField] private GameObject ChatPanel;
        [SerializeField] private ScrollRect ChatScroll;
        [SerializeField] private RectTransform ChatMessageTemplate;
        [SerializeField] private TMP_Text ChatEmpty;
        [SerializeField] private TMP_Text ChatError;
        [SerializeField] private GameInputField ChatInput;
        [SerializeField] private Button ChatSendButton;
        [SerializeField] private Button ChatEarlierButton;
        [SerializeField] private ScrollRect HistoryScroll;
        [SerializeField] private Transform HistoryIndex;
        [SerializeField] private Button HistoryRoundTemplate;
        [SerializeField] private TMP_Text HistoryEmpty;
        [SerializeField] private TMP_Text HistoryDetails;
        [SerializeField] private Transform HistoryRows;
        [SerializeField] private TMP_Text HistorySectionTemplate;
        [SerializeField] private Button HistoryBackButton;
        // Request 15 group D: the game's sounds, and the crown for the final podium.
        [SerializeField] private SoundSystem Sound;
        [SerializeField] private Sprite PodiumCrown;
        // Request 15 group C: each category's answers are chips.
        private readonly Dictionary<string, ChipList> _answerChips = new();
        private readonly Dictionary<ChipList, string> _answerCategories = new();
        private readonly Dictionary<string, TMP_Text> _answerStatuses = new();
        private readonly Dictionary<string, Button> _reviewRows = new();
        private string _answerKey;
        private string _reviewCategoryKey;
        private readonly TweenRegistry _tweens = new();
        private readonly MainMenuIntro _menuIntro = new();
        private readonly StatusBannerMotion _banner = new();
        private readonly RoundIntroMotion _roundIntro = new();
        private readonly ScoreRevealMotion _scoreReveal = new();
        private readonly HurryUpAlertMotion _hurryUpAlert = new();
        private readonly PodiumView _podium = new();
        private readonly TimerSoundCues _timerCues = new();
        private RectTransform _scoreTrophy;
        private float _lastCountdownBeepAt = float.NegativeInfinity;
        // The standings shown as score rows: everyone, or on the final results only the players below the podium.
        private IReadOnlyList<ScoreRowSnapshot> _scoreRowStandings = Array.Empty<ScoreRowSnapshot>();
        private double _serverTime;
        private double _presentationTime;
        private bool _writingHeld;
        private BootstrapUiMotion _motion;
        private ElementMotion _feedback;
        private readonly Dictionary<Button, bool> _tabSelections = new();
        private readonly Dictionary<string, bool> _reviewVotes = new();
        private readonly HashSet<ulong> _knownPlayers = new();
        private readonly HashSet<ulong> _readyPlayers = new();
        private readonly List<Transform> _waitingIcons = new();
        private GameObject _shownSubpage;
        private GameObject _profileDestination;
        private int _clockSecond;
        private int _shownCapacity;
        private string _roomListKey;
        private float _roomsRefreshAt;
        private bool _roomBrowserOpen;
        private long _lastSeenChatSequence;
        private bool _pageSwiped;
        private bool _awaitingJoinResult;
        private readonly LoadingOverlay _loading = new();
        private readonly PlayersPanel _players = new();
        // Request 16 A: short, non-modal notices about the host (who it is now, or that it went quiet).
        private const float HOST_NOTICE_SECONDS = 4f;
        private const string HOST_SILENT_NOTICE = "The host isn't responding. Hang on, the game carries on in a moment…";
        private string _shownHostKey;
        private string _hostNotice;
        private float _hostNoticeUntil;
        private BootstrapPresentation _lastConnectedPresentation;
        private IBootstrapHandler _handler;
        // Request 14: shown on the main menu while this player's seat in the room it dropped from is held.
        private Button _rejoinButton;
        private TMP_Text _rejoinLabel;
        private const int REJOIN_NAME_LENGTH = 16;
        private BootstrapPresentation _presentation;
        private string _settingsJson;
        private float _settingsApplyAt = -1f;
        private string _sentSettingsJson;
        private string _entryValidation;
        private string _settingsValidation;
        private bool _writingDonePending;
        private bool _chatSendRequested;
        private bool _chatEditedSinceSend;
        private string _roomsJson;
        private string _rosterJson;
        private bool _wasConnected;
        // True while a room the player was in recovers (reconnect, host wait, host transfer, re-admission).
        private bool _holdingRoom;
        private bool _showChat;
        private bool _showHistory;
        private int _historyRound;
        private float _historyIndexPosition = 1f;
        private ChatMessage[] _displayedMessages;
        private HistoryRoundSummary[] _displayedHistory;
        private HistoryRound _displayedHistoryDetail;
        private readonly Dictionary<long, RectTransform> _chatRows = new();
        private long? _chatAnchorSequence;
        private float _chatAnchorOffset;
        private bool _followLatestChat = true;

        public override void Initialize(IBootstrapHandler handler)
        {
            _handler = handler;
            SafeArea.Initialize();
            Sound.Initialize();
            InitializeMotion();
            _loading.Initialize(LoadingPanel, LoadingSpinner, LoadingCaption);
            Pager.Initialize(this);
            InitializeCapacitySlider();
            WritingTimer.Initialize();
            ReviewTimer.Initialize();
            ResultsTimer.Initialize();
            ResolveSettingsDetails();
            KeyboardLift.Initialize(KeyboardLiftContent);
            WarnAboutPlainTextFields();
            DoneButton.onClick.AddListener(() =>
            {
                var local = LocalParticipant();
                if (local == null) return;
                _writingDonePending = !local.Done;
                _handler.SetWritingDone(!local.Done);
                RenderWriting();
            });
            VoteButton.onClick.AddListener(() =>
            {
                var local = LocalParticipant();
                if (local != null) _handler.SetEndVote(!local.EndVote);
            });
            RetryDraftsButton.onClick.AddListener(() =>
            {
                foreach (var draft in _presentation.Drafts)
                    if (draft.CanRetry) _handler.RetryAnswer(draft.CategoryId);
            });
            WritingLeaveButton.onClick.AddListener(() => _handler.Leave());
            if (ReviewLeaveButton != null) ReviewLeaveButton.onClick.AddListener(() => _handler.Leave());
            if (ReviewDoneButton != null) ReviewDoneButton.onClick.AddListener(() =>
            {
                var review = _presentation.Lobby?.Review;
                if (review == null) return;
                var local = review.Participants.FirstOrDefault(participant => participant.ClientId == _presentation.LocalClientId);
                if (local == null) return;
                _handler.SetReviewDone(review.Round, review.CategoryId, !local.Done);
            });
            if (ResultsLeaveButton != null) ResultsLeaveButton.onClick.AddListener(() => _handler.Leave());
            ResultsHistoryButton.onClick.AddListener(() =>
            {
                int round = _presentation.Lobby.StandingsRound;
                ShowRoomTool(false, true);
                OpenHistoryRound(round);
            });
            InitializeProfilePage();
            HostButton.onClick.AddListener(() => Host(false));
            PrivateHostButton.onClick.AddListener(() => Host(true));
            JoinButton.onClick.AddListener(() =>
            {
                _entryValidation = null;
                _awaitingJoinResult = true;
                _handler.Join(JoinCodeInput.text.Trim());
            });
            RefreshButton.onClick.AddListener(() =>
            {
                _entryValidation = null;
                _handler.RefreshRooms();
            });
            ReturnButton.onClick.AddListener(() =>
            {
                _entryValidation = null;
                ReturnToMainMenu();
                _handler.Leave();
            });
            InitializeSettingsForm();
            _players.Initialize(this, PhaseButton, TabBar.transform, PlayerTemplate, StartButton, LeaveButton);
            ReadyButton.onClick.AddListener(ToggleReady);
            StartButton.onClick.AddListener(() =>
            {
                // Request 15: a change still waiting for its delay is applied first (a category being typed counts).
                // A real change asks everyone to tap Ready again, so the start waits for that instead of being refused.
                RoomSettingsForm.CommitTyping();
                if (FlushSettings())
                {
                    _settingsValidation = "Your last change was applied. Everyone taps Ready again, then start.";
                    Render(_presentation);
                    return;
                }
                _handler.StartMatch();
            });
            RetryButton.onClick.AddListener(() => _handler.RetryPublication());
            LeaveButton.onClick.AddListener(() => _handler.Leave());
            PhaseButton.onClick.AddListener(() => { _players.Close(); ShowRoomTool(false, false); });
            ChatButton.onClick.AddListener(() => { _players.Close(); ShowRoomTool(true, false); });
            HistoryButton.onClick.AddListener(() => { _players.Close(); ShowRoomTool(false, true); });
            ToolsLeaveButton.onClick.AddListener(() => _handler.Leave());
            ChatInput.onValueChanged.AddListener(_ =>
            {
                if (_chatSendRequested) _chatEditedSinceSend = true;
            });
            ChatSendButton.onClick.AddListener(() => SendChatDraft(false));
            // Request 15 group B: Enter or the keyboard's Done key sends too; the draft is never lost or sent twice.
            ChatInput.onSubmit.AddListener(_ => SendChatDraft(true));
            ChatEarlierButton.onClick.AddListener(() =>
            {
                if (_presentation.ChatMessages.Length > 0)
                    _handler.LoadEarlierChat(_presentation.ChatMessages[0].Sequence);
            });
            HistoryBackButton.onClick.AddListener(ShowHistoryIndex);
            // Added last so the scene's own navigation has already switched pages when this runs.
            foreach (var button in EntryPanel.GetComponentsInChildren<Button>(true))
                button.onClick.AddListener(AnimateSubpageEntrance);
        }

        private void OnDisable()
        {
            _roundIntro.Reset();
            _scoreReveal.Reset();
            _hurryUpAlert.Reset();
            _podium.Reset();
            _timerCues.Reset();
            _tweens.Reset();
            _motion?.Reset();
            _loading.Reset();
            ResetClockUrgency();
        }

        #region Presentation
        public override void Render(BootstrapPresentation presentation)
        {
            if (presentation.Phase != MatchPhase.Waiting || !_wasConnected)
                _settingsValidation = null;
            _presentation = presentation;
            // The view also re-renders its stored presentation, whose time is older than the last clock tick.
            if (presentation.ServerTime != _presentationTime)
                _serverTime = _presentationTime = presentation.ServerTime;
            bool connected = presentation.ConnectionStatus == ConnectionStatus.Connected;
            bool holding = !connected && (_wasConnected || _holdingRoom) && IsRoomRecovery(presentation.ConnectionStatus);
            if (holding)
            {
                _holdingRoom = true;
                RenderHeldRoom(presentation);
                return;
            }
            if (_holdingRoom && connected) ResumeHeldRoom();
            _holdingRoom = false;
            bool busy = presentation.ConnectionStatus == ConnectionStatus.Connecting ||
                presentation.ConnectionStatus == ConnectionStatus.Admitting ||
                presentation.ConnectionStatus == ConnectionStatus.Reconnecting ||
                presentation.ConnectionStatus == ConnectionStatus.WaitingForHost ||
                presentation.ConnectionStatus == ConnectionStatus.TransferringHost ||
                presentation.ConnectionStatus == ConnectionStatus.Leaving || presentation.IsExpiredReturnCleaningUp;
            bool writing = connected && (presentation.Phase == MatchPhase.Ongoing || presentation.Phase == MatchPhase.WritingLocked);
            bool reviewing = connected && (presentation.Phase == MatchPhase.Review || presentation.Phase == MatchPhase.ReviewComplete) && ReviewPanel != null;
            bool results = connected && (presentation.Phase == MatchPhase.RoundScoreboard || presentation.Phase == MatchPhase.FinalStandings) && ResultsPanel != null;
            SetInputPanel(EntryPanel, !connected);
            SetInputPanel(WaitingPanel, connected && !writing && !reviewing && !results);
            SetInputPanel(WritingPanel, writing);
            if (!writing) _writingDonePending = _writingHeld = false;
            if (ReviewPanel != null) ReviewPanel.SetActive(reviewing);
            if (ResultsPanel != null) ResultsPanel.SetActive(results);
            RenderRoomTools(connected);
            if (writing) RenderWriting();
            if (reviewing) RenderReview();
            if (results) RenderResults();
            _players.Render(presentation, connected);
            ReturnButton.gameObject.SetActive(presentation.ConnectionStatus == ConnectionStatus.Disconnected || presentation.ConnectionStatus == ConnectionStatus.Error);
            if (connected) _entryValidation = null;
            string message = _entryValidation ?? presentation.Message;
            if (connected && presentation.IsHost && presentation.PublicationFailed)
                message = "Your room couldn't be listed publicly. Tap Try Again to list it.";
            // Request 16 A: leaving goes straight to the menu; the room is released behind it (buttons wait for it).
            RenderLoading(presentation, busy && presentation.ConnectionStatus != ConnectionStatus.Leaving);
            // Keep the old text while the banner slides away.
            bool routineEntry = presentation.ConnectionStatus == ConnectionStatus.Entry && _entryValidation == null &&
                (string.IsNullOrEmpty(message) || message == "Create or join a room." || message == "Host or enter a join code." ||
                 message == "Create a room, browse public rooms, or enter a private code.");
            bool routineConnected = connected && presentation.ConnectionStatus == ConnectionStatus.Connected &&
                !(presentation.IsHost && presentation.PublicationFailed) && !IsProblemMessage(message);
            bool showStatus = !busy && !routineEntry && !routineConnected && !string.IsNullOrEmpty(message);
            string hostNotice = connected ? HostNotice(presentation) : null;
            if (hostNotice != null)
            {
                showStatus = true;
                message = hostNotice;
            }
            if (showStatus) Status.text = message;
            _banner.SetVisible(showStatus);
            Status.color = hostNotice == null && (presentation.ConnectionStatus == ConnectionStatus.Error || presentation.ConnectionStatus == ConnectionStatus.Disconnected)
                ? new Color32(105, 22, 33, 255) : new Color32(23, 43, 66, 255);
            HostButton.interactable = PrivateHostButton.interactable = JoinButton.interactable = !busy;
            SetInputAvailable(RoomNameInput, !busy);
            CapacitySlider.interactable = !busy;
            SetInputAvailable(JoinCodeInput, !busy);
            ProfilePage.SetAvailable(!busy);
            RefreshButton.interactable = !busy && !presentation.RoomsLoading;
            RenderRooms(presentation, busy);
            RenderRejoin(presentation, connected, busy);
            if (connected && presentation.Lobby != null && presentation.Lobby.Settings != null)
            {
                var lobby = presentation.Lobby;
                var settings = presentation.EditableSettings ?? lobby.Settings;
                bool editing = presentation.IsHost && lobby.Phase == MatchPhase.Waiting && presentation.EditableSettings != null;
                var settingsDescription = presentation.IsHost
                    ? "Changes apply as you make them. If anything changed, everyone taps Ready again."
                    : "Only the host can change these settings.";
                string settingsFeedback = _settingsValidation ?? presentation.SettingsError;
                if (!string.IsNullOrEmpty(settingsFeedback)) settingsDescription += "\n" + settingsFeedback;
                if (SettingsDetails != null) SettingsDetails.text = settingsDescription;
                SessionDetails.text = presentation.JoinCode;
                if (RoomPrivacyLabel != null) RoomPrivacyLabel.text = presentation.IsPrivate ? "Private" : "Public";
                if (RoomPlayersLabel != null) RoomPlayersLabel.text = lobby.Players.Length + "/" + presentation.MaximumPlayers;
                if (RoomCodeBadge != null) RoomCodeBadge.text = presentation.JoinCode;
                PhaseDetails.text = lobby.Players.Length < 2
                    ? "Waiting for friends… Share the room code to invite them!"
                    : lobby.CanStart ? (presentation.IsHost ? "Everyone's ready — start the game!" : "Everyone's ready! Waiting for the host to start.") : "Waiting for everyone to tap Ready.";
                if (!string.IsNullOrEmpty(presentation.MatchError)) PhaseDetails.text += "\n" + presentation.MatchError;
                if (SettingsDetails == null) PhaseDetails.text += "\n" + settingsDescription;
                string json = JsonUtility.ToJson(settings);
                // While the host has a change waiting to apply or is typing a category, the form keeps it.
                bool changePending = editing && (_settingsApplyAt >= 0f || RoomSettingsForm.IsTyping);
                if (_settingsJson != json && !changePending)
                {
                    _settingsJson = json;
                    RoomSettingsForm.Show(settings);
                }
                RoomSettingsForm.SetEditable(editing);
                StartButton.gameObject.SetActive(presentation.IsHost);
                StartButton.interactable = lobby.CanStart;
                var local = lobby.Players.FirstOrDefault(p => p.ClientId == presentation.LocalClientId);
                ReadyButton.interactable = local != null && lobby.Phase == MatchPhase.Waiting;
                ReadyButton.GetComponentInChildren<TMP_Text>(true).text = local != null && local.IsReady ? "Not Ready" : "I'm Ready!";
                RenderRoster(presentation);
            }
            if (!connected && _wasConnected)
            {
                _shownHostKey = null;
                _hostNoticeUntil = 0f;
                ReturnToMainMenu();
                _settingsJson = _rosterJson = _answerKey = _reviewCategoryKey = _sentSettingsJson = null;
                _settingsApplyAt = -1f;
                _reviewRows.Clear();
                JoinCodeInput.SetTextWithoutNotify(string.Empty);
                SessionDetails.text = PhaseDetails.text = string.Empty;
                ClearRows(Roster, PlayerTemplate);
                _knownPlayers.Clear();
                _readyPlayers.Clear();
                _waitingIcons.Clear();
                _reviewVotes.Clear();
                _menuIntro.Request();
            }
            _wasConnected = connected;
            LeaveButton.interactable = !busy;
            RetryButton.gameObject.SetActive(connected && presentation.IsHost && presentation.PublicationFailed);
            RenderReveals(connected, writing, results);
            RenderMotion(connected, writing, reviewing, results);
            RenderLoops();
            RenderJoinResult(connected, busy);
            _menuIntro.Present(connected, busy);
        }

        private static bool IsRoomRecovery(ConnectionStatus status)
        {
            return status == ConnectionStatus.Reconnecting || status == ConnectionStatus.WaitingForHost ||
                status == ConnectionStatus.TransferringHost || status == ConnectionStatus.Admitting;
        }

        // QA Low 7: while the room recovers, the last game screen (writing, review, results or waiting room) stays
        // instead of the main menu. Nothing is re-rendered from the recovering presentation, whose lobby may be empty.
        // Request 16 A: no blocking overlay while the host changes or this player reconnects, only the status notice at
        // the top; typed answers are kept and sent once the room is back, other taps do nothing meanwhile.
        private void RenderHeldRoom(BootstrapPresentation presentation)
        {
            _loading.Hide();
            Status.text = LoadingCaptionFor(presentation);
            Status.color = new Color32(23, 43, 66, 255);
            _banner.SetVisible(true);
            LeaveButton.interactable = false;
            _menuIntro.Present(false, true);
        }

        // Request 16 A: "Host changed" for a few seconds after the host is someone else, and a quiet-host notice while
        // the current host sends nothing. Null when neither applies.
        private string HostNotice(BootstrapPresentation presentation)
        {
            var host = presentation.Lobby?.Players?.FirstOrDefault(player => player.IsHost);
            string hostKey = host?.PlayerKey;
            if (!string.IsNullOrEmpty(hostKey))
            {
                if (_shownHostKey != null && hostKey != _shownHostKey)
                {
                    _hostNotice = host.ClientId == presentation.LocalClientId
                        ? "Host changed: you're the host now."
                        : "Host changed: " + host.DisplayName + " is the host now.";
                    _hostNoticeUntil = Time.unscaledTime + HOST_NOTICE_SECONDS;
                    Debug.Log("[Host] " + _hostNotice, this);
                }
                _shownHostKey = hostKey;
            }
            if (presentation.HostSilent) return HOST_SILENT_NOTICE;
            return Time.unscaledTime < _hostNoticeUntil ? _hostNotice : null;
        }

        // Player client IDs can change across a host migration, so rebuild the ID-keyed rows on return.
        private void ResumeHeldRoom()
        {
            _settingsJson = _rosterJson = _answerKey = _reviewCategoryKey = null;
            _knownPlayers.Clear();
            _readyPlayers.Clear();
        }

        private void RenderLoading(BootstrapPresentation presentation, bool busy)
        {
            if (!busy)
            {
                _loading.Hide();
                return;
            }

            string caption = LoadingCaptionFor(presentation);
            _loading.Show(caption);
        }

        private static string LoadingCaptionFor(BootstrapPresentation presentation)
        {
            if (presentation.IsExpiredReturnCleaningUp) return "Tidying up…";

            switch (presentation.ConnectionStatus)
            {
                case ConnectionStatus.Connecting:
                    return presentation.Message == "Creating room..." ? "Creating your room…" : "Joining room…";
                case ConnectionStatus.Admitting:
                    return "Getting you seated…";
                case ConnectionStatus.Reconnecting:
                    return presentation.RecoverySeconds > 0
                        ? "Reconnecting… " + presentation.RecoverySeconds + "s"
                        : "Reconnecting…";
                case ConnectionStatus.WaitingForHost:
                    return presentation.RecoverySeconds > 0
                        ? "Waiting for the host… " + presentation.RecoverySeconds + "s"
                        : "Waiting for the host…";
                case ConnectionStatus.TransferringHost:
                    return "Passing the host role…";
                case ConnectionStatus.Leaving:
                    return "Leaving room…";
                default:
                    return "Loading…";
            }
        }

        private static bool IsProblemMessage(string message)
        {
            if (string.IsNullOrEmpty(message)) return false;

            string lower = message.ToLowerInvariant();
            return lower.Contains("fail") || lower.Contains("could not") || lower.Contains("couldn't") ||
                lower.Contains("unable") || lower.Contains("error");
        }

        private void ReturnToMainMenu()
        {
            if (MainMenu == null) return;
            foreach (var page in EntrySubpages) SetInputPanel(page, false);
            SetInputPanel(ProfilePage.gameObject, false);
            _profileDestination = null;
            MainMenu.SetActive(true);
            _shownSubpage = null;
            var scroll = EntryPanel.GetComponent<ScrollRect>();
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void RenderMotion(bool connected, bool writing, bool reviewing, bool results)
        {
            GameObject screen = EntryPanel;
            if (connected)
            {
                screen = WaitingPanel;
                if (_showChat) screen = ChatPanel;
                else if (_showHistory) screen = HistoryScroll.gameObject;
                else if (writing) screen = WritingPanel;
                else if (reviewing) screen = ReviewPanel;
                else if (results) screen = ResultsPanel;
            }
            bool swiped = _pageSwiped;
            _pageSwiped = false;
            if (_motion.ChangeScreen(screen)) PlayScreenEntrance(screen, swiped);

            if (!connected)
            {
                if (_presentation.ConnectionStatus == ConnectionStatus.Entry ||
                    _presentation.ConnectionStatus == ConnectionStatus.Leaving ||
                    _presentation.ConnectionStatus == ConnectionStatus.Disconnected ||
                    _presentation.ConnectionStatus == ConnectionStatus.Error)
                    _lastConnectedPresentation = default;
                return;
            }

            var previous = _lastConnectedPresentation;
            _lastConnectedPresentation = _presentation;
            var lobby = _presentation.Lobby;
            var previousLobby = previous.Lobby;
            RenderHurryUpAlert(writing);
            if (lobby == null || _showChat || _showHistory) return;

            if (writing && lobby.Round != null)
            {
                var round = lobby.Round;
                var previousRound = previousLobby?.Round;
                bool newRound = previousRound?.Number != round.Number;
                if (newRound && !_roundIntro.IsPlaying)
                {
                    if (RoundLetterTile != null && RoundLetterTile.gameObject.activeInHierarchy)
                        _feedback.Accent(RoundLetterTile);
                    else
                        _feedback.Accent(WritingDetails);
                }
                var previousParticipant = previousRound?.Participants.FirstOrDefault(player => player.ClientId == previous.LocalClientId);
                if (!newRound && previousParticipant?.Done == false && LocalParticipant()?.Done == true)
                {
                    _feedback.Accent(DoneButton.GetComponentInChildren<TMP_Text>());
                    _feedback.Pop(DoneButton, DONE_STAMP_SCALE);
                }
            }

            if (reviewing && lobby.Review != null)
            {
                var review = lobby.Review;
                var previousReview = previousLobby?.Review;
                bool newCategory = previousReview?.Round != review.Round || previousReview.CategoryId != review.CategoryId;
                if (!newCategory)
                {
                    var before = previousReview.Participants.FirstOrDefault(player => player.ClientId == previous.LocalClientId);
                    var after = review.Participants.FirstOrDefault(player => player.ClientId == _presentation.LocalClientId);
                    if (before?.Done == false && after?.Done == true)
                        _feedback.Accent(ReviewDoneButton.GetComponentInChildren<TMP_Text>());
                }
            }

            if (results && lobby.StandingsRound > 0 && lobby.Standings.Length > 0 &&
                (previousLobby?.StandingsRound != lobby.StandingsRound || previousLobby.Standings.Length == 0 ||
                    previousLobby.Phase != lobby.Phase) && !_scoreReveal.IsPlaying)
                _feedback.Accent(ResultsDetails);
        }

        public override void RenderClock(double serverTime)
        {
            _serverTime = serverTime;
            if (ReviewPanel != null && ReviewPanel.activeSelf)
            {
                RenderReviewClock(serverTime);
                return;
            }
            if (ResultsPanel != null && ResultsPanel.activeSelf)
            {
                RenderResultsClock(serverTime);
                return;
            }
            var round = _presentation.Lobby?.Round;
            if (round == null || !WritingPanel.activeSelf) return;
            // No new state arrives when writing opens, so the clock is what unlocks the inputs.
            if (_writingHeld && serverTime >= round.WritingStartsAt)
            {
                _writingHeld = false;
                RenderWriting();
                _feedback.Pop(WritingTimer.Clock, CLOCK_POP_SCALE);
                return;
            }
            RenderWritingClock(round, serverTime);
        }

        // Request 15 group C: timers are a clock with the seconds, not "Time left" text.
        private void RenderWritingClock(RoundSnapshot round, double serverTime)
        {
            bool held = serverTime < round.WritingStartsAt;
            bool hurryUp = round.Stage == WritingStage.HurryUp;
            // The countdown starts when writing does, so the intro is not counted.
            double remaining = Math.Max(0, Math.Ceiling(round.Deadline - Math.Max(serverTime, round.WritingStartsAt)));
            int secondsLeft = -1;
            if (round.Stage == WritingStage.Locked)
            {
                WritingTimer.ShowStopped();
                WritingTimer.SetCaption("Pens down!");
            }
            else if (held)
            {
                WritingTimer.ShowWaiting();
                WritingTimer.SetCaption("Get ready");
            }
            else if (!round.HasDeadline)
            {
                WritingTimer.ShowInfinite();
                WritingTimer.SetCaption(null);
            }
            else
            {
                secondsLeft = (int)remaining;
                WritingTimer.ShowCountdown(secondsLeft, WritingCountdownLength(round), hurryUp);
                WritingTimer.SetCaption(hurryUp ? "Hurry up!" : null);
            }
            RenderClockUrgency(secondsLeft);
            bool timeUp = round.Stage == WritingStage.Locked &&
                (round.LockReason == WritingLockReason.WritingDeadline || round.LockReason == WritingLockReason.HurryUpDeadline);
            double deadline = round.HasDeadline ? round.Deadline : double.MaxValue;
            PlayTimerCue("writing:" + round.Number, secondsLeft, deadline, serverTime, timeUp);
        }

        private static double WritingCountdownLength(RoundSnapshot round)
        {
            if (round.Stage == WritingStage.HurryUp) return round.HurryUpDeadline - round.HurryUpStartedAt;
            if (round.HasWritingDeadline) return round.WritingDeadline - round.WritingStartsAt;
            return round.Deadline - round.WritingStartsAt;
        }

        private void RenderReviewClock(double serverTime)
        {
            var review = _presentation.Lobby?.Review;
            if (review == null)
            {
                ReviewTimer.ShowWaiting();
                return;
            }

            int secondsLeft = (int)Math.Max(0, Math.Ceiling(review.Deadline - serverTime));
            double length = _presentation.Lobby.Settings?.ReviewSeconds ?? secondsLeft;
            ReviewTimer.ShowCountdown(secondsLeft, length, false);
            PlayTimerCue("review:" + review.Round + ":" + review.CategoryId, secondsLeft, review.Deadline, serverTime, false);
            if (serverTime >= review.Deadline)
            {
                ReviewDoneButton.interactable = false;
                foreach (var row in _reviewRows.Values) row.interactable = false;
            }
        }

        private void RenderResultsClock(double serverTime)
        {
            var lobby = _presentation.Lobby;
            if (lobby?.Phase == MatchPhase.FinalStandings)
            {
                // No countdown here; following "final" ends the last review countdown (silently, request 16 A).
                PlayTimerCue("final", -1, double.MaxValue, serverTime, false);
                return;
            }
            if (lobby == null)
            {
                ResultsTimer.ShowWaiting();
                ResultsTimer.SetCaption("Tallying scores");
                return;
            }

            bool waitingForPlayers = lobby.Phase == MatchPhase.RoundScoreboard &&
                lobby.Players.Length < MatchSystem.MINIMUM_ROUND_PLAYERS && serverTime >= lobby.ScoreboardDeadline;
            if (waitingForPlayers)
            {
                ResultsTimer.ShowWaiting();
                ResultsTimer.SetCaption("Waiting for another player");
                return;
            }

            int secondsLeft = (int)Math.Max(0, Math.Ceiling(lobby.ScoreboardDeadline - serverTime));
            ResultsTimer.ShowCountdown(secondsLeft, SCOREBOARD_SECONDS, false);
            ResultsTimer.SetCaption("Next round");
            PlayTimerCue("results:" + lobby.StandingsRound, secondsLeft, lobby.ScoreboardDeadline, serverTime, false);
        }

        private RoundParticipant LocalParticipant()
        {
            return _presentation.Lobby?.Round?.Participants.FirstOrDefault(p => p.ClientId == _presentation.LocalClientId);
        }

        private void RenderWriting()
        {
            var lobby = _presentation.Lobby;
            var round = lobby?.Round;
            RenderRoundLetter(round?.Letter);
            if (round == null || lobby.Settings == null)
            {
                WritingDetails.text = "Getting the next round ready…";
                ReleaseInputFocus(AnswerList);
                AnswerList.gameObject.SetActive(false);
                UpdateFeedback(WritingFeedback, null);
                DoneButton.interactable = VoteButton.interactable = RetryDraftsButton.interactable = false;
                return;
            }
            var local = LocalParticipant();
            bool open = round.Stage != WritingStage.Locked && lobby.Phase == MatchPhase.Ongoing;
            _writingHeld = _serverTime < round.WritingStartsAt;
            // Request 15 group C: pinned beside the big letter, so the line stays short.
            WritingDetails.text = "Round " + round.Number + " of " + lobby.Settings.Rounds +
                "\n" + (local == null ? "Joining next round" : local.Done ? "All done!" : "Starts with " + round.Letter);
            WritingRoster.text = string.Join("\n", lobby.Players.Select(player =>
            {
                var participant = round.Participants.FirstOrDefault(p => p.ClientId == player.ClientId);
                return player.DisplayName + (participant == null ? "  ·  watching" : participant.Done ? "  ·  done" : "  ·  writing…");
            }));
            if (local == null)
                WritingRoster.text += "\nThis round: " + string.Join(", ", lobby.Settings.Categories.Select(c => c.Name));
            string key = round.Number + ":" + (local != null) + ":" + string.Join(";", lobby.Settings.Categories.Select(c => c.Id));
            if (_answerKey != key)
            {
                _answerKey = key;
                _writingDonePending = false;
                ReleaseInputFocus(AnswerList);
                foreach (Transform child in AnswerList)
                    if (child != AnswerTemplate.transform)
                    {
                        child.gameObject.SetActive(false);
                        Destroy(child.gameObject);
                    }
                _answerChips.Clear();
                _answerCategories.Clear();
                _answerStatuses.Clear();
                if (local != null)
                {
                    foreach (var category in lobby.Settings.Categories)
                    {
                        var row = Instantiate(AnswerTemplate, AnswerList);
                        row.name = "Answer_" + category.Id;
                        var chips = row.GetComponentInChildren<ChipList>(true);
                        var caption = row.Find("Category").GetComponent<TMP_Text>();
                        var hint = (category.Description + " " + category.Examples).Trim();
                        string safeName = category.Name.Replace("<", "‹");
                        string safeHint = hint.Replace("<", "‹");
                        caption.richText = true;
                        caption.text = string.IsNullOrEmpty(hint)
                            ? "<size=120%><b>" + safeName + "</b></size>"
                            : "<size=120%><b>" + safeName + "</b></size>\n<size=85%>" + safeHint + "</size>";
                        var card = row.GetComponent<Image>();
                        if (card != null)
                        {
                            var index = _answerChips.Count % 3;
                            card.color = index == 0 ? new Color32(255, 217, 228, 255) :
                                index == 1 ? new Color32(255, 236, 180, 255) : new Color32(191, 235, 255, 255);
                        }
                        var status = row.Find("DraftStatus").GetComponent<TMP_Text>();
                        string categoryId = category.Id;
                        // Every chip, and the text being typed for the next one, is sent as the player's answers.
                        chips.Initialize(this);
                        chips.SetLimits(0, AnswerParser.MAX_LINE_LENGTH);
                        string letter = round.Letter;
                        chips.SetValidity(answer => StartsWithLetter(answer, letter));
                        _answerChips.Add(categoryId, chips);
                        _answerCategories.Add(chips, categoryId);
                        _answerStatuses.Add(categoryId, status);
                        row.gameObject.SetActive(true);
                    }
                }
            }
            AnswerList.gameObject.SetActive(local != null);
            foreach (var pair in _answerChips)
            {
                var draft = _presentation.Drafts.FirstOrDefault(d => d.CategoryId == pair.Key);
                var chips = pair.Value;
                bool editable = open && !_writingHeld && local != null && !local.Done && draft.CanEdit;
                chips.SetEditable(editable);
                // The chip being typed owns its caret and keyboard; the saved answers redraw the chips otherwise.
                var draftAnswers = AnswerLines(draft.Text);
                bool differs = string.Join("\n", draftAnswers) != string.Join("\n", chips.Values());
                if (!chips.IsTyping && differs) chips.SetItems(draftAnswers);
                // Request 15 group C review: the problem is said once, on its own card, in chip words.
                string status = draft.NeedsCorrection ? WrongLetterNotice(chips.Values(), round.Letter, draft.Status)
                    : ChipWording(draft.Status);
                _answerStatuses[pair.Key].text = status;
            }
            DoneButton.gameObject.SetActive(local != null);
            var writingLocked = local != null && local.IsWritingLocked;
            DoneButton.GetComponentInChildren<TMP_Text>(true).text = writingLocked ? "Finished" :
                local != null && local.Done ? "Keep Writing" : "I'm Done!";
            DoneButton.interactable = open && !_writingHeld && local != null && !writingLocked;
            bool voting = open && local != null && !_writingHeld;
            VoteButton.gameObject.SetActive(voting);
            VoteButton.interactable = voting;
            VoteButton.GetComponentInChildren<TMP_Text>(true).text = (local != null && local.EndVote ? "Cancel vote to end" : "Vote to end round") +
                "  (" + round.YesVotes + "/" + round.VoteThreshold + ")";
            bool canRetry = open && local != null && !local.Done && !writingLocked &&
                _presentation.Drafts.Any(draft => draft.CanRetry);
            RetryDraftsButton.gameObject.SetActive(canRetry);
            RetryDraftsButton.interactable = canRetry;
            string feedback = _presentation.MatchError;
            if (!string.IsNullOrEmpty(feedback) || !open || local == null || local.Done) _writingDonePending = false;
            if (open && local != null && !local.Done)
            {
                var invalid = _presentation.Drafts.FirstOrDefault(draft => draft.NeedsCorrection);
                if (invalid.CategoryId != null)
                {
                    // The card under the answers says what is wrong; nothing is repeated above the cards.
                    _writingDonePending = false;
                }
                else if (canRetry)
                {
                    feedback = "Some answers didn't save. Tap Try Again, then finish.";
                    _writingDonePending = false;
                }
                else if (_writingDonePending)
                    feedback = "Saving your answers…";
            }
            else if (open && writingLocked && local.Done && string.IsNullOrEmpty(feedback))
            {
                // QA N7: the Finished button can't be pressed, so say why.
                bool startedCountdown = round.HasTrigger && round.TriggerClientId == local.ClientId;
                feedback = startedCountdown
                    ? "You started the hurry-up, so your answers are final."
                    : "Your answers are locked for this round.";
            }
            UpdateFeedback(WritingFeedback, feedback);
            RenderClock(_serverTime);
        }

        private void RenderRoundLetter(string letter)
        {
            if (RoundLetterTile == null || RoundLetter == null || RoundLetters == null) return;

            var sprite = LetterSprite(letter);
            RoundLetter.sprite = sprite;
            RoundLetterTile.gameObject.SetActive(sprite != null);
        }

        private Sprite LetterSprite(string letter)
        {
            var index = string.IsNullOrEmpty(letter) ? -1 : char.ToUpperInvariant(letter[0]) - 'A';
            return RoundLetters != null && index >= 0 && index < RoundLetters.Length ? RoundLetters[index] : null;
        }

        public void OnChipsChanged(ChipList list, bool typingOnly)
        {
            if (!_answerCategories.TryGetValue(list, out var categoryId)) return;

            string text = string.Join("\n", list.Values());
            _handler.EditAnswer(categoryId, text);
        }

        // The saved draft is one answer per line; empty lines are not answers.
        private static List<string> AnswerLines(string draftText)
        {
            var lines = new List<string>();
            var parts = (draftText ?? string.Empty).Replace("\r", string.Empty).Split('\n');
            foreach (var part in parts)
            {
                string answer = part.Trim();
                if (answer.Length > 0) lines.Add(answer);
            }
            return lines;
        }

        private static bool StartsWithLetter(string answer, string letter)
        {
            if (string.IsNullOrEmpty(answer) || string.IsNullOrEmpty(letter)) return true;

            string first = char.ToUpperInvariant(answer[0]).ToString();
            return first == letter;
        }

        // The answer checks count lines; on screen each answer is a chip, so name the chip instead.
        private static string WrongLetterNotice(List<string> answers, string letter, string checkStatus)
        {
            var wrong = answers.Where(answer => !StartsWithLetter(answer, letter)).ToList();
            if (wrong.Count == 0) return ChipWording(checkStatus);

            string first = wrong[0].Replace("<", "‹");
            if (first.Length > 24) first = first.Substring(0, 24) + "…";
            if (wrong.Count == 1) return first + " doesn't start with " + letter + ", so it won't count.";
            return first + " and " + (wrong.Count - 1) + " more don't start with " + letter + ", so they won't count.";
        }

        private static string ChipWording(string status)
        {
            string wording = (status ?? string.Empty).Replace("line(s)", "answer(s)").Replace("lines", "answers");
            return wording.Replace("Line ", "Answer ");
        }

        private void RenderReview()
        {
            var lobby = _presentation.Lobby;
            var review = lobby?.Review;
            if (review == null || lobby.Settings == null)
            {
                ReviewDetails.text = lobby?.Phase == MatchPhase.ReviewComplete ? "Adding up the scores…" : "Getting answers ready…";
                ReviewTimer.ShowWaiting();
                UpdateFeedback(ReviewFeedback, LockedDraftNotice());
                ReviewDoneButton.interactable = false;
                ClearRows(ReviewAnswerList, ReviewAnswerTemplate);
                _reviewRows.Clear();
                _reviewCategoryKey = null;
                CompletedCategories.text = lobby?.Settings == null ? string.Empty : FormatCompletedCategories(lobby);
                return;
            }
            int index = Array.FindIndex(lobby.Settings.Categories, category => category.Id == review.CategoryId);
            var current = index >= 0 ? lobby.Settings.Categories[index] : null;
            string categoryName = (current?.Name ?? review.CategoryId).Replace("<", "‹");
            ReviewDetails.richText = true;
            ReviewDetails.text = "<size=130%><b>" + categoryName + "</b></size>" +
                "\nCategory " + (index + 1) + " of " + lobby.Settings.Categories.Length + "  ·  Letter " + lobby.Round?.Letter +
                "\n<size=85%>Tap an answer you think is wrong</size>";
            var local = review.Participants.FirstOrDefault(participant => participant.ClientId == _presentation.LocalClientId);
            bool open = lobby.Phase == MatchPhase.Review && _presentation.ServerTime < review.Deadline;
            string feedback = _presentation.ReviewError;
            if (!string.IsNullOrEmpty(feedback))
                feedback += open ? " Please try again." : "";
            if (local == null) feedback = "You'll join in next round.";
            UpdateFeedback(ReviewFeedback, CombineFeedback(feedback, LockedDraftNotice()));
            ReviewDoneButton.interactable = local != null && open;
            int doneCount = review.Participants.Count(participant => participant.Done);
            ReviewDoneButton.GetComponentInChildren<TMP_Text>(true).text = local == null ? "Watching" :
                local.Done ? "Not Done Yet" : "Looks Good!";
            ReviewDoneButton.GetComponentInChildren<TMP_Text>(true).text += " (" + doneCount + " / " + review.Participants.Length + ")";
            string categoryKey = review.Round + ":" + review.CategoryId;
            bool newCategory = _reviewCategoryKey != categoryKey;
            if (newCategory)
            {
                _reviewVotes.Clear();
                _reviewCategoryKey = categoryKey;
                ClearRows(ReviewAnswerList, ReviewAnswerTemplate);
                _reviewRows.Clear();
            }
            CompletedCategories.text = review.Answers.Length == 0 ? "Nobody answered this one.\n" : string.Empty;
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
                    header.targetGraphic.enabled = false;
                    SetRowLabel(header, "Answer", DisplayNameOrDefault(answer.AuthorDisplayName));
                    SetRowAvatar(header, answer.AuthorAvatarFace, answer.AuthorAvatarColor);
                    SetRowLabel(header, "Status", null);
                    SetRowLabel(header, "Votes", null);
                    SetRowPart(header, "Votes Pill", false);
                    SetRowPart(header, "Author Icon", false);
                }
                bool newRow = !_reviewRows.TryGetValue(answer.AnswerId, out var row);
                if (newRow)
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
                        _handler.SetInvalidVote(currentReview.Round, currentReview.CategoryId, answerId, !voted);
                    });
                    _reviewRows.Add(answerId, row);
                }
                bool ownAnswer = answer.AuthorClientId == _presentation.LocalClientId;
                bool votedInvalid = answer.InvalidVoterClientIds.Contains(_presentation.LocalClientId);
                row.interactable = local != null && open && !ownAnswer && answer.EligibleOthers > 0;
                int threshold = (answer.EligibleOthers + 1) / 2;
                string hint = ownAnswer ? "Your answer" : local == null || answer.EligibleOthers == 0 ? string.Empty :
                    votedInvalid ? "You voted no · tap to undo" : "Tap to vote no";
                SetRowLabel(row, "Answer", answer.Text);
                SetRowLabel(row, "Status", hint);
                SetRowLabel(row, "Votes", answer.InvalidVotes + "/" + threshold);
                SetRowPart(row, "Votes Pill", true);
                SetRowPart(row, "Author Icon", false);
                SetRowPart(row, "Avatar", false);
                var rowCard = row.targetGraphic as Image;
                Color cardColor = answer.IsValid ? Color.white : new Color32(255, 214, 214, 255);
                if (rowCard != null)
                {
                    if (newRow) rowCard.color = cardColor;
                    else _feedback.FadeColor(rowCard, cardColor);
                }
                AnimateVoteToggle(row, answer.AnswerId, votedInvalid);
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
                    SetRowLabel(row, "Answer", DisplayNameOrDefault(player?.DisplayName));
                    SetRowLabel(row, "Status", "No answer");
                    SetRowPart(row, "Votes Pill", false);
                    SetRowPart(row, "Author Icon", false);
                    SetRowAvatar(row, player?.AvatarFace, player?.AvatarColor ?? 0);
                }
            CompletedCategories.text += FormatCompletedCategories(lobby);
            if (newCategory) AnimateReviewCategory();
            RenderClock(_presentation.ServerTime);
        }

        private void RenderResults()
        {
            var lobby = _presentation.Lobby;
            if (lobby == null || lobby.Settings == null)
            {
                ResultsHistoryButton.gameObject.SetActive(false);
                ResultsDetails.text = "Adding up the scores…";
                ResultsStandings.text = string.Empty;
                if (ScoreRowTemplate != null) ScoreRowTemplate.parent.gameObject.SetActive(false);
                _podium.Hide();
                _scoreRowStandings = Array.Empty<ScoreRowSnapshot>();
                ResultsTimer.ShowWaiting();
                UpdateFeedback(ResultsFeedback, null);
                return;
            }
            bool final = lobby.Phase == MatchPhase.FinalStandings;
            bool scoresAvailable = lobby.StandingsRound > 0 && lobby.Standings.Length > 0;
            ResultsDetails.text = final ? "Final Results" : "Round " + lobby.CurrentRound + " of " + lobby.Settings.Rounds;
            if (!final && LocalParticipant() == null)
                ResultsDetails.text += "\nYou'll join in next round";
            ResultsTimer.gameObject.SetActive(!final);
            // Request 15 group D: the podium is the final results' centrepiece, so the trophy steps aside.
            if (_scoreTrophy != null) _scoreTrophy.gameObject.SetActive(!final);
            ResultsHistoryButton.gameObject.SetActive(lobby.History.Any(round => round.Round == lobby.StandingsRound));
            UpdateFeedback(ResultsFeedback, LockedDraftNotice());
            if (!scoresAvailable)
            {
                ResultsStandings.text = "Adding up the scores…";
                ResultsHistoryButton.gameObject.SetActive(false);
                _podium.Hide();
                _scoreRowStandings = Array.Empty<ScoreRowSnapshot>();
                RenderClock(_serverTime);
                return;
            }
            IReadOnlyList<ScoreRowSnapshot> rowStandings = lobby.Standings;
            if (final) rowStandings = _podium.Render(lobby.Standings);
            else _podium.Hide();
            _scoreRowStandings = rowStandings;
            var lines = new StringBuilder();
            lines.AppendLine("Standings");
            foreach (var scorer in lobby.Standings)
                lines.AppendLine(scorer.Rank + ". " + scorer.DisplayName + "   +" +
                    scorer.RoundPoints + "   " + scorer.TotalPoints + " pts");
            var scores = lines.ToString();
            string scoreRowsKey = scores + final + rowStandings.Count + string.Join(";", lobby.Standings.Select(scorer => scorer.AvatarFace + "|" + scorer.AvatarColor));
            if (ScoreRowTemplate == null) ResultsStandings.text = scores;
            else
            {
                ResultsStandings.text = final ? "Everyone else" : "Leaderboard";
                ResultsStandings.transform.parent.gameObject.SetActive(!final || rowStandings.Count > 0);
                ScoreRowTemplate.parent.gameObject.SetActive(true);
                if (_scoreRowsKey != scoreRowsKey)
                {
                    _scoreRowsKey = scoreRowsKey;
                    // A running reveal holds the old rows.
                    _scoreReveal.Complete();
                    foreach (Transform child in ScoreRowTemplate.parent)
                    {
                        if (child == ScoreRowTemplate) continue;
                        child.gameObject.SetActive(false);
                        Destroy(child.gameObject);
                    }
                    foreach (var scorer in rowStandings)
                    {
                        var row = Instantiate(ScoreRowTemplate, ScoreRowTemplate.parent);
                        SetRowLabel(row, "Rank", scorer.Rank.ToString());
                        SetRowLabel(row, "Name", scorer.DisplayName);
                        SetRowAvatar(row, scorer.AvatarFace, scorer.AvatarColor);
                        SetRowLabel(row, "Round Points", "+" + scorer.RoundPoints);
                        SetRowLabel(row, "Total", scorer.TotalPoints.ToString());
                        var badge = FindPart(row, "Rank Badge")?.GetComponent<Image>();
                        if (badge != null) badge.color = RankColor(scorer.Rank);
                        var card = row.GetComponent<Image>();
                        if (card != null && scorer.Rank == 1) card.color = new Color32(255, 240, 190, 255);
                        row.gameObject.SetActive(true);
                    }
                }
            }
            RenderClock(_serverTime);
        }

        private string FormatCompletedCategories(LobbySnapshot lobby)
        {
            if (lobby.CompletedCategories == null || lobby.CompletedCategories.Length == 0) return string.Empty;
            var lines = new StringBuilder();
            lines.AppendLine("\nScored so far");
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
                    (string.IsNullOrEmpty(award.SelectedAnswer) ? "no answer" : award.SelectedAnswer) +
                    " — " + award.Points + " pts");
                foreach (var decision in result.Decisions.Where(item => item.PlayerKey == award.PlayerKey))
                    lines.AppendLine("    " + decision.Text + " — " + (decision.IsValid ? "counts" : "rejected"));
            }
            foreach (var decision in result.Decisions.Where(item => !result.Awards.Any(award => award.PlayerKey == item.PlayerKey)))
                lines.AppendLine("  " + decision.DisplayName + ": " + decision.Text + " — " +
                    (decision.IsValid ? "counts" : "rejected"));
        }

        private void ResolveSettingsDetails()
        {
            if (SettingsDetails != null) return;
            // Older loaded scenes (including MPPM clones) predate this serialized binding.
            // Search only this view's owned room panel, including its inactive content.
            foreach (var label in WaitingPanel.GetComponentsInChildren<TMP_Text>(true))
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
            string key = busy + ":" + presentation.RoomsLoading + ":" + string.Join(";", presentation.Rooms.Select(r => r.Id + r.Name + r.PlayerCount + r.MaximumPlayers + r.IsOngoing + r.CurrentRound + r.IsJoinable + r.IsFinished));
            string feedback = string.Empty;
            if (presentation.RoomsLoading) feedback = "Looking for rooms…";
            else if (presentation.RoomsRefreshFailed)
                feedback = "Couldn't load rooms. Trying again shortly.";
            else if (!presentation.RoomsLoaded && presentation.Rooms.Length == 0)
                feedback = "Looking for rooms…";
            else if (presentation.Rooms.Length == 0)
                feedback = "No open rooms right now. Why not host one?";
            UpdateFeedback(EmptyRooms, feedback);
            if (key == _roomsJson) return;
            _roomsJson = key;
            ClearRows(RoomList, RoomTemplate);
            var rows = new List<RectTransform>();
            foreach (var room in presentation.Rooms)
            {
                var row = Instantiate(RoomTemplate, RoomList);
                rows.Add((RectTransform)row.transform);
                row.gameObject.SetActive(true);
                string state = room.IsOngoing ? "Round " + room.CurrentRound : "Open";
                if (room.IsFinished) state = "Finished";
                else if (!room.IsJoinable) state = room.PlayerCount >= room.MaximumPlayers ? "Full" : "Closed";
                SetRowLabel(row, "Name", room.Name);
                SetRowLabel(row, "Players", room.PlayerCount + "/" + room.MaximumPlayers);
                SetRowLabel(row, "State", state);
                row.interactable = !busy && room.IsJoinable;
                string id = room.Id;
                row.onClick.AddListener(() =>
                {
                    _entryValidation = null;
                    _handler.JoinRoom(id);
                });
            }
            AnimateRoomList(presentation, rows);
        }

        private void RenderRoster(BootstrapPresentation presentation)
        {
            var lobby = presentation.Lobby;
            var away = lobby.AwayPlayers ?? Array.Empty<LobbyPlayer>();
            string key = presentation.IsHost + ":" + string.Join(";", lobby.Players.Select(p => p.ClientId + "|" + p.DisplayName + "|" + p.AvatarFace + "|" + p.AvatarColor + "|" + p.IsReady + p.IsHost)) +
                ":away:" + string.Join(";", away.Select(p => p.PlayerKey + "|" + p.DisplayName + "|" + p.AvatarFace + "|" + p.AvatarColor));
            if (key == _rosterJson) return;
            _rosterJson = key;
            ClearRows(Roster, PlayerTemplate);
            _waitingIcons.Clear();
            bool firstRoster = _knownPlayers.Count == 0;
            var joinedRows = new List<RectTransform>();
            foreach (var player in lobby.Players)
            {
                var row = Instantiate(PlayerTemplate, Roster);
                row.gameObject.SetActive(true);
                bool isLocal = player.ClientId == presentation.LocalClientId;
                SetRowLabel(row, "Name", player.DisplayName + (isLocal ? " (You)" : string.Empty));
                SetRowLabel(row, "Hint", null);
                SetRowAvatar(row, player.AvatarFace, player.AvatarColor);
                SetRowPart(row, "Host Icon", player.IsHost);
                SetRowPart(row, "Player Icon", false);
                SetRowPart(row, "Ready Icon", player.IsReady);
                SetRowPart(row, "Waiting Icon", !player.IsReady);
                // Request 16 A: kicking is in the host's Players panel only.
                row.interactable = false;
                ulong id = player.ClientId;

                bool joined = !_knownPlayers.Contains(id);
                if (joined && !firstRoster) joinedRows.Add((RectTransform)row.transform);
                var waitingIcon = FindPart(row.transform, "Waiting Icon");
                if (!player.IsReady && waitingIcon != null) _waitingIcons.Add(waitingIcon);
                bool turnedReady = player.IsReady && !joined && !_readyPlayers.Contains(id);
                if (turnedReady) _feedback.Pop(FindPart(row.transform, "Ready Icon"), READY_POP_SCALE);
            }
            // Dropped players who may still return. The host removes them from the Players panel (QA Low 9, request 16).
            foreach (var player in away)
            {
                var row = Instantiate(PlayerTemplate, Roster);
                row.gameObject.SetActive(true);
                SetRowLabel(row, "Name", player.DisplayName);
                SetRowLabel(row, "Hint", "Reconnecting…");
                SetRowAvatar(row, player.AvatarFace, player.AvatarColor);
                SetRowPart(row, "Host Icon", false);
                SetRowPart(row, "Player Icon", false);
                SetRowPart(row, "Ready Icon", false);
                SetRowPart(row, "Waiting Icon", false);
                row.interactable = false;
            }
            _knownPlayers.Clear();
            _knownPlayers.UnionWith(lobby.Players.Select(player => player.ClientId));
            _readyPlayers.Clear();
            _readyPlayers.UnionWith(lobby.Players.Where(player => player.IsReady).Select(player => player.ClientId));
            if (Roster.gameObject.activeInHierarchy) _motion.PopIn(joinedRows);
        }

        // Request 16 A: the host kicks from the Players panel in any phase.
        public void KickPlayer(ulong clientId) { _handler.Kick(clientId); }
        public void KickAwayPlayer(string playerKey) { _handler.KickAway(playerKey); }
        public void OnPlayersPanelChanged() { Render(_presentation); }

        private void ClearRows(Transform parent, Button template)
        {
            foreach (Transform child in parent)
            {
                if (child == template.transform) continue;
                // Destroy waits for the end of the frame, so hide the row from this frame's layout and motion.
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }
        #endregion

        #region Chat and History
        public void OnPageSwiped(int page)
        {
            _pageSwiped = true;
            ShowRoomTool(page == PAGE_CHAT, page == PAGE_HISTORY);
        }

        private void ShowRoomTool(bool showChat, bool showHistory)
        {
            bool closingChat = _showChat && !showChat;
            _showChat = showChat;
            _showHistory = showHistory;
            if (closingChat) _handler.ClearChatFeedback();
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
                _lastSeenChatSequence = 0;
                _followLatestChat = true;
                _chatSendRequested = false;
                _chatEditedSinceSend = false;
                ChatInput.ReplaceText(string.Empty);
                foreach (var row in _chatRows.Values)
                {
                    row.gameObject.SetActive(false);
                    Destroy(row.gameObject);
                }
                _chatRows.Clear();
            }
            bool toolOpen = connected && (_showChat || _showHistory);
            int page = !connected ? PAGE_GAME : _showChat ? PAGE_CHAT : _showHistory ? PAGE_HISTORY : PAGE_GAME;
            SetInputPanel(ChatPanel, connected);
            HistoryScroll.gameObject.SetActive(connected);
            if (!_showChat) ReleaseInputFocus(ChatPanel.transform);
            Pager.SetInteractable(connected);
            Pager.ShowPage(page, connected && _wasConnected);
            if (connected) ReconcileChatSend();
            if (TabBar != null) TabBar.SetActive(connected);
            bool playersOpen = connected && _players.IsOpen;
            PhaseButton.interactable = toolOpen || playersOpen;
            ChatButton.interactable = !_showChat || playersOpen;
            HistoryButton.interactable = !_showHistory || playersOpen;
            RenderTab(PhaseButton, !toolOpen && !playersOpen);
            RenderTab(ChatButton, _showChat && !playersOpen);
            RenderTab(HistoryButton, _showHistory && !playersOpen);
            RenderTab(_players.Tab, playersOpen);
            if (!connected) return;

            RenderChat();
            RenderHistory();
        }

        private void RenderTab(Button tab, bool selected)
        {
            bool known = _tabSelections.TryGetValue(tab, out bool wasSelected);
            if (known && wasSelected == selected) return;
            _tabSelections[tab] = selected;

            var background = tab.targetGraphic;
            if (background != null) background.color = selected ? Color.white : Color.clear;

            var label = tab.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(selected);

            var icon = tab.transform.Find("Icon") as RectTransform;
            if (icon == null) return;

            float lift = selected ? TAB_ICON_LIFT : 0f;
            float scale = selected ? TAB_ICON_SELECTED_SCALE : 1f;
            _feedback.SelectTab(icon, label, lift, scale, known);
        }

        private void RenderChat()
        {
            string feedback = _presentation.ChatError;
            string rejected = _presentation.RejectedChatText;
            if (!string.IsNullOrEmpty(rejected) && rejected != ChatInput.text)
                feedback += "\nNot sent: " + rejected;
            UpdateFeedback(ChatError, feedback);
            ChatSendButton.interactable = !_presentation.ChatSending;
            ChatEarlierButton.interactable = !_presentation.ChatSending;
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
            bool hadTranscript = _displayedMessages != null;
            var arrivedRows = new List<RectTransform>();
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
                    if (message.Sequence > _lastSeenChatSequence) arrivedRows.Add(row);
                }
                row.transform.SetSiblingIndex(i + 3);
                SetRowLabel(row, "Author", message.Author);
                SetRowAvatar(row, message.AuthorFace, message.AuthorColor);
                SetRowLabel(row, "Body", message.Text);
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
            if (messages.Length > 0) _lastSeenChatSequence = messages[messages.Length - 1].Sequence;
            if (hadTranscript && _showChat) _motion.SlideIn(arrivedRows);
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
                if (top + row.rect.height < offset) continue;
                _chatAnchorSequence = message.Sequence;
                _chatAnchorOffset = offset - top;
                break;
            }
        }

        private static float ChatRowTop(RectTransform rect)
        {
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
                var lobby = _presentation.Lobby;
                RenderHistoryIndex(lobby?.Settings == null ? null : lobby.History);
                return;
            }

            string text = null;
            HistoryRound detail = null;
            if (_presentation.SelectedHistoryRound != _historyRound || _presentation.HistoryLoading)
                text = "Loading round " + _historyRound + "…";
            else if (!string.IsNullOrEmpty(_presentation.HistoryError) || _presentation.HistoryDetail == null)
                text = "Couldn't load this round. Go back and try again.";
            else
                detail = _presentation.HistoryDetail;
            HistoryDetails.gameObject.SetActive(detail == null);
            HistoryRows.gameObject.SetActive(detail != null);
            if (HistoryDetails.text != text) HistoryDetails.text = text;
            RenderHistoryDetail(detail);
        }

        private void RenderHistoryIndex(HistoryRoundSummary[] index)
        {
            HistoryEmpty.text = index == null ? "Loading…" : "No rounds played yet.";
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
                button.GetComponentInChildren<TMP_Text>(true).text = "Round " + round.Round + "  ·  letter " + round.Letter;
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

            AddHistorySection("Round " + detail.Summary.Round + "  ·  letter " + detail.Summary.Letter);
            var lines = new StringBuilder();
            foreach (var category in detail.Categories)
            {
                lines.Clear();
                lines.AppendLine(category.Label);
                AppendCategoryResult(lines, category.Result);
                AddHistorySection(lines.ToString());
            }
            lines.Clear();
            lines.AppendLine("Leaderboard after this round");
            foreach (var player in detail.Standings)
                lines.AppendLine(player.Rank + ". " + player.DisplayName + " — " + player.RoundPoints + " this round  ·  " + player.TotalPoints + " total");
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

        #region Input and feedback
        // Request 15 group B: every text field must be a GameInputField to get the phone fixes.
        private void WarnAboutPlainTextFields()
        {
            foreach (var input in GetComponentsInChildren<TMP_InputField>(true))
            {
                if (input is GameInputField) continue;
                Debug.LogWarning("[Input] " + input.name + " is a plain TMP_InputField; run Tools/NamePlaceThing/Upgrade Text Fields.", input);
            }
        }

        private void SendChatDraft(bool fromKeyboard)
        {
            if (_chatSendRequested || _presentation.ChatSending ||
                _presentation.ConnectionStatus != ConnectionStatus.Connected) return;
            var text = ChatInput.text;
            // Closing the keyboard on an empty box is not a send; the button keeps the host's empty-message reply.
            if (fromKeyboard && string.IsNullOrWhiteSpace(text)) return;
            _chatSendRequested = true;
            _chatEditedSinceSend = false;
            // Request 15: the message leaves the box and shows in the list at once; a rejection puts it back.
            ChatInput.ReplaceText(string.Empty);
            _handler.SendChat(text);
        }

        private static void SetInputPanel(GameObject panel, bool active)
        {
            if (panel.activeSelf == active) return;
            if (!active) ReleaseInputFocus(panel.transform);
            panel.SetActive(active);
        }

        private static void SetInputAvailable(TMP_InputField input, bool available)
        {
            if (!available && input.interactable)
            {
                ReleaseInputFocus(input.transform);
                input.DeactivateInputField();
            }
            input.interactable = available;
        }

        private static void ReleaseInputFocus(Transform owner)
        {
            var events = EventSystem.current;
            var selected = events?.currentSelectedGameObject;
            if (selected != null && selected.TryGetComponent<TMP_InputField>(out _) &&
                (selected.transform == owner || selected.transform.IsChildOf(owner)))
                events.SetSelectedGameObject(null);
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

        private static void SetRowLabel(Component row, string partName, string value)
        {
            var part = FindPart(row.transform, partName);
            if (part == null) return;

            var label = part.GetComponent<TMP_Text>();
            if (label == null) return;

            label.text = value ?? string.Empty;
            part.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        private static void SetRowAvatar(Component row, string face, int color)
        {
            var part = FindPart(row.transform, "Avatar");
            if (part == null) return;

            part.gameObject.SetActive(true);
            var avatar = part.GetComponent<AvatarView>();
            if (avatar != null) avatar.Render(face, color);
        }

        private static string DisplayNameOrDefault(string displayName)
        {
            return string.IsNullOrEmpty(displayName) ? PlayerProfileRules.DEFAULT_NAME : displayName;
        }

        private static void SetRowPart(Component row, string partName, bool active)
        {
            var part = FindPart(row.transform, partName);
            if (part != null) part.gameObject.SetActive(active);
        }

        private static Color RankColor(int rank)
        {
            if (rank == 1) return new Color32(255, 200, 40, 255);
            if (rank == 2) return new Color32(190, 205, 220, 255);
            if (rank == 3) return new Color32(225, 140, 80, 255);
            return new Color32(150, 205, 240, 255);
        }

        private static void UpdateFeedback(TMP_Text label, string feedback)
        {
            label.text = feedback ?? string.Empty;
            label.gameObject.SetActive(!string.IsNullOrEmpty(feedback));
        }

        private static string CombineFeedback(string first, string second)
        {
            if (string.IsNullOrEmpty(first)) return second;
            if (string.IsNullOrEmpty(second)) return first;
            return first + "\n" + second;
        }

        private string LockedDraftNotice()
        {
            if (LocalParticipant() == null || _presentation.Lobby.Round.Stage != WritingStage.Locked) return null;
            var unsaved = _presentation.Drafts.Where(draft => draft.HasUnsavedChanges);
            var categories = _presentation.Lobby.Settings?.Categories;
            if (categories == null) return null;
            var names = categories.Where(category => unsaved.Any(draft => draft.CategoryId == category.Id))
                .Select(category => category.Name).ToArray();
            return names.Length == 0 ? null : "Didn't save in time: " + string.Join(", ", names) +
                ". Your last saved answer was used.";
        }

        private void ReconcileChatSend()
        {
            if (!_chatSendRequested || _presentation.ChatSending) return;
            bool rejected = _presentation.RejectedChatText != null;
            if (rejected && !_chatEditedSinceSend && string.IsNullOrEmpty(ChatInput.text))
                ChatInput.ReplaceText(_presentation.RejectedChatText);
            _chatSendRequested = false;
        }

        #endregion

        #region Motion
        private void InitializeMotion()
        {
            _motion = new BootstrapUiMotion(_tweens);
            _feedback = new ElementMotion(_tweens);
            _banner.Initialize(StatusBanner, Status.gameObject, _tweens);
            _menuIntro.Initialize(MainMenu, transform, _tweens);
            _menuIntro.Request();
            var loadingOverlay = LoadingPanel == null ? null : LoadingPanel.transform;
            _roundIntro.Initialize(this, transform, loadingOverlay, RoundLetterTile,
                RoundLetter, RoundLetters, AnswerList, AnswerTemplate, _tweens);
            _hurryUpAlert.Initialize(transform, loadingOverlay, WritingTimer, ResultsDetails, _tweens);
            _scoreTrophy = ResultsPanel == null ? null : FindPart(ResultsPanel.transform, "Score Trophy") as RectTransform;
            _scoreReveal.Initialize(ResultsPanel, _scoreTrophy, ResultsDetails, ScoreRowTemplate, _tweens);
            InitializePodium();
            // Row templates are included, so the rows cloned from them squash too.
            foreach (var button in GetComponentsInChildren<Button>(true))
            {
                var squash = button.gameObject.AddComponent<ButtonSquash>();
                squash.Initialize();
            }
        }

        private void RenderReveals(bool connected, bool writing, bool results)
        {
            var status = _presentation.ConnectionStatus;
            bool leftRoom = status == ConnectionStatus.Entry || status == ConnectionStatus.Leaving ||
                status == ConnectionStatus.Disconnected || status == ConnectionStatus.Error;
            // A new match counts rounds from one again. A reconnect keeps what was already shown.
            bool betweenMatches = connected && _presentation.Phase == MatchPhase.Waiting;
            if (leftRoom || betweenMatches)
            {
                _roundIntro.Reset();
                _scoreReveal.Reset();
                _hurryUpAlert.Reset();
                _podium.Reset();
                _timerCues.Reset();
                if (leftRoom) Sound.StopAll();
                return;
            }

            bool onGamePage = !_showChat && !_showHistory;
            var lobby = _presentation.Lobby;
            var round = writing ? lobby?.Round : null;
            if (round == null) _roundIntro.Complete();
            else
                _roundIntro.Present(round.Number, LetterSprite(round.Letter), round.WritingStartsAt - _serverTime,
                    onGamePage && round.Stage != WritingStage.Locked);

            bool scoresAvailable = results && lobby?.Settings != null && lobby.StandingsRound > 0 &&
                lobby.Standings.Length > 0;
            // Request 15 group D: on the final results the rows are only the players below the podium.
            if (scoresAvailable && onGamePage) _scoreReveal.Present(lobby.StandingsRound, _scoreRowStandings);
            else _scoreReveal.Complete();
            bool podium = scoresAvailable && lobby.Phase == MatchPhase.FinalStandings;
            if (podium && onGamePage) _podium.Present(lobby.StandingsRound);
            else _podium.Complete();
        }

        private void RenderHurryUpAlert(bool writing)
        {
            var round = writing ? _presentation.Lobby?.Round : null;
            // Writing that ends during the alert (everyone Done) takes the alert with it.
            if (round == null || round.Stage == WritingStage.Locked)
            {
                _hurryUpAlert.Complete();
                return;
            }
            if (round.Stage != WritingStage.HurryUp) return;

            bool onGamePage = !_showChat && !_showHistory;
            double secondsSinceStart = _serverTime - round.HurryUpStartedAt;
            _hurryUpAlert.Present(round.Number, secondsSinceStart, onGamePage);
        }

        /// <summary>Request 15 group D: the final podium sits above the score rows, its fireworks over the results screen.</summary>
        private void InitializePodium()
        {
            if (ResultsPanel == null || ScoreRowTemplate == null) return;

            var rows = ScoreRowTemplate.parent;
            var content = (RectTransform)rows.parent;
            var standingsCard = ResultsStandings.transform.parent;
            int index = standingsCard.parent == content ? standingsCard.GetSiblingIndex() : rows.GetSiblingIndex();
            var avatar = FindPart(ScoreRowTemplate, "Avatar") as RectTransform;
            var name = FindPart(ScoreRowTemplate, "Name")?.GetComponent<TMP_Text>();
            var pedestal = ScoreRowTemplate.GetComponent<Image>()?.sprite;
            var spark = FindPart(ScoreRowTemplate, "Rank Badge")?.GetComponent<Image>()?.sprite;
            var effects = CreateEffectsLayer(ResultsPanel.transform);
            _podium.Initialize(content, index, avatar, ResultsDetails, name, pedestal, PodiumCrown, spark, effects, _tweens);
        }

        private static RectTransform CreateEffectsLayer(Transform screen)
        {
            var layer = (RectTransform)new GameObject("Fireworks", typeof(RectTransform)).transform;
            layer.SetParent(screen, false);
            layer.gameObject.layer = screen.gameObject.layer;
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = Vector2.zero;
            layer.offsetMax = Vector2.zero;
            layer.SetAsLastSibling();
            return layer;
        }

        private void PlayScreenEntrance(GameObject screen, bool swiped)
        {
            // The entry panel has the menu intro. Writing and results are left for their own reveals.
            if (screen == EntryPanel || screen == WritingPanel || screen == ResultsPanel) return;

            if (screen == HistoryScroll.gameObject)
            {
                _motion.PopIn(HistoryEntranceItems());
                return;
            }

            // A swiped page is already on screen, so fading it in again would make it blink.
            if (swiped) return;

            var items = BootstrapUiMotion.ContentOf(screen);
            _motion.SlideIn(items);
        }

        private List<RectTransform> HistoryEntranceItems()
        {
            var items = new List<RectTransform>();
            foreach (var item in BootstrapUiMotion.ContentOf(HistoryScroll.gameObject))
            {
                if (item == HistoryIndex) BootstrapUiMotion.AddActiveChildren(items, HistoryIndex, null);
                else items.Add(item);
            }
            return items;
        }

        private void AnimateSubpageEntrance()
        {
            var subpage = EntrySubpages.FirstOrDefault(page => page.activeInHierarchy);
            if (subpage == null && ProfilePage.gameObject.activeInHierarchy) subpage = ProfilePage.gameObject;
            if (subpage == _shownSubpage) return;

            _shownSubpage = subpage;
            if (subpage == null) return;

            var items = BootstrapUiMotion.ContentOf(subpage);
            _motion.SlideIn(items);
        }

        private void AnimateRoomList(BootstrapPresentation presentation, List<RectTransform> rows)
        {
            string listKey = string.Join(";", presentation.Rooms.Select(room => room.Id));
            if (listKey == _roomListKey) return;

            _roomListKey = listKey;
            if (RoomList.gameObject.activeInHierarchy) _motion.PopIn(rows);
        }

        private void AnimateReviewCategory()
        {
            if (!ReviewPanel.activeInHierarchy) return;

            var items = new List<RectTransform> { (RectTransform)ReviewDetails.transform.parent };
            BootstrapUiMotion.AddActiveChildren(items, ReviewAnswerList, ReviewAnswerTemplate.transform);
            _motion.PopIn(items);
        }

        private void AnimateVoteToggle(Button row, string answerId, bool votedInvalid)
        {
            bool known = _reviewVotes.TryGetValue(answerId, out bool previousVote);
            _reviewVotes[answerId] = votedInvalid;
            if (known && previousVote != votedInvalid)
                _feedback.Pop(FindPart(row.transform, "Votes Pill"), VOTE_POP_SCALE);
        }

        private void RenderLoops()
        {
            if (StartButton.gameObject.activeInHierarchy && StartButton.interactable)
                _feedback.StartPulse(StartButton);
            else
                _feedback.StopScale(StartButton);

            for (int i = 0; i < _waitingIcons.Count; i++)
            {
                var icon = _waitingIcons[i];
                if (icon == null) continue;
                if (icon.gameObject.activeInHierarchy) _feedback.StartBounce(icon, i, _waitingIcons.Count);
                else _feedback.StopScale(icon);
            }
        }

        private void RenderClockUrgency(int secondsLeft)
        {
            bool urgent = secondsLeft >= 0 && secondsLeft <= CLOCK_URGENT_SECONDS;
            if (secondsLeft == _clockSecond) return;

            _clockSecond = secondsLeft;
            if (urgent && secondsLeft > 0) _feedback.Pop(WritingTimer.Clock, CLOCK_POP_SCALE);
        }

        private void ResetClockUrgency()
        {
            _clockSecond = -1;
        }

        private void RenderJoinResult(bool connected, bool busy)
        {
            if (!_awaitingJoinResult || busy) return;

            bool failed = _presentation.ConnectionStatus == ConnectionStatus.Error || _entryValidation != null;
            if (!connected && !failed) return;

            _awaitingJoinResult = false;
            if (failed) _feedback.Shake((RectTransform)JoinCodeInput.transform);
        }
        #endregion

        #region Sounds
        /// <summary>
        /// Request 15 group D: the visible countdown's beep in its last seconds; request 16 A: the alarm only when writing
        /// time (or hurry-up) runs out, see TimerSoundCues.AlarmsWhenUp.
        /// </summary>
        private void PlayTimerCue(string countdown, int secondsLeft, double deadline, double serverTime, bool timeUp)
        {
            var cue = _timerCues.Tick(countdown, secondsLeft, deadline, serverTime, timeUp);
            // The alarm may belong to the countdown that just ended, so it names the moment rather than this countdown.
            if ((cue & TimerCue.Alarm) != 0) Sound.PlayAlarm("time up (now showing " + countdown + ")");
            if ((cue & TimerCue.Beep) == 0) return;

            // A client's clock can settle by a second as a countdown starts (4 then 3 within a frame or two): one beep.
            float now = Time.unscaledTime;
            if (now - _lastCountdownBeepAt < MIN_COUNTDOWN_BEEP_GAP) return;

            _lastCountdownBeepAt = now;
            Sound.PlayBeep(1f, countdown + " " + secondsLeft + "s");
        }

        public void OnDrawLetterShown(float pitch, bool picked)
        {
            Sound.PlayBeep(pitch, picked ? "letter draw pick" : "letter draw");
        }
        #endregion

        #region Player Intent
        private void InitializeProfilePage()
        {
            ProfilePage.Initialize(this);
            HostMenuButton.onClick.AddListener(() => ShowProfilePage(EntrySubpages[ENTRY_PAGE_HOST]));
            FindMenuButton.onClick.AddListener(() => ShowProfilePage(EntrySubpages[ENTRY_PAGE_JOIN]));
            CreateRejoinButton();
        }

        // The Rejoin button is a copy of the Join menu button made here, with the copied navigation replaced.
        private void CreateRejoinButton()
        {
            _rejoinButton = Instantiate(FindMenuButton, FindMenuButton.transform.parent);
            _rejoinButton.name = "Rejoin Menu Button";
            _rejoinButton.transform.SetSiblingIndex(HostMenuButton.transform.GetSiblingIndex());
            _rejoinButton.onClick = new Button.ButtonClickedEvent();
            _rejoinButton.onClick.AddListener(() =>
            {
                _entryValidation = null;
                _handler.Rejoin();
            });
            _rejoinLabel = _rejoinButton.GetComponentInChildren<TMP_Text>(true);
            _rejoinButton.gameObject.SetActive(false);
        }

        private void RenderRejoin(BootstrapPresentation presentation, bool connected, bool busy)
        {
            if (_rejoinButton == null) return;
            var show = !connected && presentation.RejoinSeconds > 0;
            _rejoinButton.gameObject.SetActive(show);
            if (!show) return;
            _rejoinButton.interactable = !busy;
            if (_rejoinLabel == null) return;
            var name = presentation.RejoinRoomName;
            if (name.Length > REJOIN_NAME_LENGTH) name = name.Substring(0, REJOIN_NAME_LENGTH) + "…";
            var minutes = presentation.RejoinSeconds / 60;
            var seconds = presentation.RejoinSeconds % 60;
            _rejoinLabel.text = "Rejoin " + name + " (" + minutes + ":" + seconds.ToString("00") + ")";
        }

        private void ShowProfilePage(GameObject destination)
        {
            _profileDestination = destination;
            MainMenu.SetActive(false);
            foreach (var page in EntrySubpages) SetInputPanel(page, false);
            var profile = _presentation.LocalProfile;
            // First-time players start with an empty name so they type their own.
            if (!_presentation.HasSavedProfile)
                profile = new PlayerProfile { Name = string.Empty, Face = PlayerProfileRules.DEFAULT_FACE, Color = 0 };
            ProfilePage.Show(profile);
            SetInputPanel(ProfilePage.gameObject, true);
        }

        public void OnProfileConfirmed(PlayerProfile profile)
        {
            _handler.SetProfile(profile);
            var destination = _profileDestination;
            if (destination == null) return;

            SetInputPanel(ProfilePage.gameObject, false);
            SetInputPanel(destination, true);
        }

        public void OnProfileCancelled()
        {
            ReturnToMainMenu();
        }

        private void Host(bool isPrivate)
        {
            _entryValidation = null;
            int capacity = Mathf.RoundToInt(CapacitySlider.value);
            if (capacity < MINIMUM_PLAYERS || capacity > MAXIMUM_PLAYERS)
            {
                _entryValidation = "Choose between 2 and 20 players.";
                Render(_presentation);
                return;
            }
            // Request 15 group C: the room starts with the settings chosen on this screen.
            var settings = HostSettingsForm.Read(capacity, true, out string settingsError);
            // The host's own rules check the settings too, so a room never starts with defaults by surprise.
            if (settings != null && !new LobbyRules().TryValidate(settings, null, out _, out settingsError))
                settings = null;
            if (settings == null)
            {
                _entryValidation = settingsError;
                HostSettingsForm.ShowFeedback(settingsError);
                Render(_presentation);
                return;
            }
            HostSettingsForm.ShowFeedback(null);
            _handler.Host(RoomNameInput.text.Trim(), isPrivate, capacity, settings);
        }

        private void InitializeCapacitySlider()
        {
            CapacitySlider.minValue = MINIMUM_PLAYERS;
            CapacitySlider.maxValue = MAXIMUM_PLAYERS;
            CapacitySlider.wholeNumbers = true;
            CapacitySlider.onValueChanged.AddListener(ShowCapacity);
            ShowCapacity(CapacitySlider.value);
        }

        private void ShowCapacity(float value)
        {
            int capacity = Mathf.RoundToInt(value);
            CapacityValue.text = capacity.ToString();
            if (capacity == _shownCapacity) return;
            _shownCapacity = capacity;
            _feedback.Pop(CapacityValue.transform.parent, CAPACITY_POP_SCALE);
        }

        private void ToggleReady()
        {
            var local = _presentation.Lobby.Players.FirstOrDefault(p => p.ClientId == _presentation.LocalClientId);
            if (local != null) _handler.SetReady(!local.IsReady);
        }

        #endregion

        #region Settings form
        // Request 15: every change is sent after a short pause; Start sends a pending change at once.
        private void InitializeSettingsForm()
        {
            int capacity = Mathf.RoundToInt(CapacitySlider.value);
            var rules = new LobbyRules();
            HostSettingsForm.Initialize(this, rules.CreateDefaults(capacity));
            RoomSettingsForm.Initialize(this, rules.CreateDefaults(capacity));
        }

        public void OnSettingsFormChanged(SettingsForm form)
        {
            if (form == RoomSettingsForm)
            {
                ScheduleSettingsApply();
                return;
            }

            // The host screen's settings are read when the room is created.
            HostSettingsForm.ShowFeedback(null);
        }

        private void Update()
        {
            _players.Tick();
            if (_hostNoticeUntil > 0f && Time.unscaledTime >= _hostNoticeUntil)
            {
                _hostNoticeUntil = 0f;
                Render(_presentation);
            }
            RefreshOpenRoomList();
            if (_settingsApplyAt < 0f || Time.realtimeSinceStartup < _settingsApplyAt) return;
            FlushSettings();
        }

        private void ScheduleSettingsApply()
        {
            if (!CanEditSettings()) return;
            _settingsApplyAt = Time.realtimeSinceStartup + SETTINGS_APPLY_DELAY;
        }

        private bool CanEditSettings()
        {
            return _presentation.IsHost && _presentation.Lobby?.Phase == MatchPhase.Waiting && _presentation.EditableSettings != null;
        }

        // True when a change that clears Ready was sent.
        private bool FlushSettings()
        {
            if (_settingsApplyAt < 0f) return false;
            _settingsApplyAt = -1f;
            if (!CanEditSettings()) return false;
            var settings = ReadSettingsForm();
            if (settings == null)
            {
                Render(_presentation);
                return false;
            }
            var json = JsonUtility.ToJson(settings);
            var current = JsonUtility.ToJson(_presentation.EditableSettings);
            if (json == _sentSettingsJson && json == current) return false;
            _sentSettingsJson = json;
            bool changed = !LobbyRules.HaveSameSettings(_presentation.EditableSettings, settings);
            Debug.Log("[Settings] Applied without Save: " + json.Length + " bytes, changed=" + changed);
            _handler.UpdateSettings(settings);
            return changed;
        }

        private LobbySettings ReadSettingsForm()
        {
            _settingsValidation = null;
            int capacity = _presentation.EditableSettings.MaximumPlayers;
            var settings = RoomSettingsForm.Read(capacity, false, out string error);
            _settingsValidation = error;
            return settings;
        }
        #endregion

        #region Room list
        // Request 15 group C: the room list loads when it opens and keeps itself fresh while open.
        private void RefreshOpenRoomList()
        {
            var browser = EntrySubpages[ENTRY_PAGE_JOIN];
            bool open = browser.activeInHierarchy;
            bool opened = open && !_roomBrowserOpen;
            _roomBrowserOpen = open;
            if (!open) return;

            float now = Time.realtimeSinceStartup;
            if (opened) _roomsRefreshAt = now;
            var status = _presentation.ConnectionStatus;
            bool outOfRoom = status == ConnectionStatus.Entry || status == ConnectionStatus.Disconnected ||
                status == ConnectionStatus.Error;
            bool idle = outOfRoom && !_presentation.RoomsLoading;
            if (now < _roomsRefreshAt || !idle) return;

            _roomsRefreshAt = now + ROOM_REFRESH_SECONDS;
            _handler.RefreshRooms();
        }
        #endregion
    }
}


