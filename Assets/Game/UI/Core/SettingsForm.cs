using System;
using System.Collections.Generic;
using NamePlaceThing.Match;
using TMPro;
using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: the game settings as steppers, switches and category chips, with no number or yes/no text
    /// fields. The host screen and the waiting room each have one. Writing time has an ∞ stop, which turns the
    /// hurry-up timer on and locks it (LobbySettings.HasHurryUp); the host's own hurry-up choice comes back when ∞ is
    /// left again.
    /// </summary>
    public sealed class SettingsForm : MonoBehaviour, IOptionStepperHandler, IChipListHandler
    {
        public const int MINIMUM_CATEGORIES = 3;
        public const int MAXIMUM_CATEGORIES = 20;
        private const int CATEGORY_NAME_LENGTH = 40;
        private static readonly int[] ROUND_STOPS = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 15, 20, 26 };
        private static readonly int[] WRITING_STOPS = { 30, 45, 60, 90, 120, 180, 240, 300, 420, 600, OptionStepper.INFINITE };
        private static readonly int[] REVIEW_STOPS = { 10, 15, 20, 30, 45, 60, 90, 120, 180, 300 };
        private static readonly int[] HURRY_UP_STOPS = { 5, 10, 15, 20, 30, 45, 60, 90, 120 };

        [SerializeField] private OptionStepper Rounds;
        [SerializeField] private OptionStepper WritingTime;
        [SerializeField] private OptionStepper ReviewTime;
        [SerializeField] private SwitchToggle HurryUp;
        [SerializeField] private OptionStepper HurryUpTime;
        [SerializeField] private SwitchToggle MaskWords;
        [SerializeField] private ChipList Categories;
        [SerializeField] private TMP_Text Feedback;

        private ISettingsFormHandler _handler;
        private LobbySettings _basis;
        private bool _hurryUpChoice;
        private int _finiteWritingSeconds = 60;
        private bool _editable = true;

        /// <summary>True while a category name is being typed, so an echo from the host must not redraw the form.</summary>
        public bool IsTyping => Categories.IsTyping;

        public void Initialize(ISettingsFormHandler handler, LobbySettings settings)
        {
            _handler = handler;
            Rounds.Initialize(this, ROUND_STOPS, settings.Rounds);
            WritingTime.Initialize(this, WRITING_STOPS, settings.WritingSeconds);
            ReviewTime.Initialize(this, REVIEW_STOPS, settings.ReviewSeconds);
            HurryUpTime.Initialize(this, HURRY_UP_STOPS, settings.TickTickSeconds);
            HurryUp.Initialize();
            MaskWords.Initialize();
            HurryUp.Toggle.onValueChanged.AddListener(OnHurryUpSwitched);
            MaskWords.Toggle.onValueChanged.AddListener(_ => _handler.OnSettingsFormChanged(this));
            Categories.Initialize(this);
            Categories.SetLimits(MAXIMUM_CATEGORIES, CATEGORY_NAME_LENGTH);
            Show(settings);
            ShowFeedback(null);
        }

        #region Showing
        /// <summary>Shows these settings. The category being typed is kept.</summary>
        public void Show(LobbySettings settings)
        {
            _basis = settings;
            _hurryUpChoice = settings.TickTickEnabled;
            _finiteWritingSeconds = settings.WritingSeconds;
            Rounds.SetValueWithoutNotify(settings.Rounds);
            int writing = settings.WritingTimeInfinite ? OptionStepper.INFINITE : settings.WritingSeconds;
            WritingTime.SetValueWithoutNotify(writing);
            ReviewTime.SetValueWithoutNotify(settings.ReviewSeconds);
            HurryUpTime.SetValueWithoutNotify(settings.TickTickSeconds);
            MaskWords.SetIsOnWithoutNotify(settings.MaskVulgarWords);
            var names = new List<string>();
            foreach (var category in settings.Categories ?? Array.Empty<CategorySettings>()) names.Add(category.Name);
            Categories.SetItems(names);
            RefreshHurryUp();
        }

        public void SetEditable(bool editable)
        {
            _editable = editable;
            Rounds.SetEditable(editable);
            WritingTime.SetEditable(editable);
            ReviewTime.SetEditable(editable);
            MaskWords.SetInteractable(editable, false);
            Categories.SetEditable(editable);
            RefreshHurryUp();
        }

        public void ShowFeedback(string feedback)
        {
            if (Feedback == null) return;

            Feedback.text = feedback ?? string.Empty;
            Feedback.gameObject.SetActive(!string.IsNullOrEmpty(feedback));
        }

        private void RefreshHurryUp()
        {
            bool infinite = WritingTime.IsInfinite;
            // Infinite writing time forces the hurry-up timer on.
            HurryUp.SetIsOnWithoutNotify(infinite || _hurryUpChoice);
            HurryUp.SetInteractable(_editable && !infinite, infinite);
            HurryUpTime.SetEditable(_editable);
            HurryUpTime.SetLocked(!HurryUp.Toggle.isOn);
        }
        #endregion

        #region Changes
        public void OnStepperChanged(OptionStepper stepper)
        {
            if (stepper == WritingTime)
            {
                if (!WritingTime.IsInfinite) _finiteWritingSeconds = WritingTime.Value;
                RefreshHurryUp();
            }
            _handler.OnSettingsFormChanged(this);
        }

        public void OnChipsChanged(ChipList list, bool typingOnly)
        {
            // A half-typed category is not a change yet; it counts once it becomes a chip.
            if (typingOnly) return;
            _handler.OnSettingsFormChanged(this);
        }

        /// <summary>Turns the category being typed into a chip now.</summary>
        public void CommitTyping()
        {
            Categories.CommitTyping();
        }

        private void OnHurryUpSwitched(bool isOn)
        {
            if (WritingTime.IsInfinite) return;

            _hurryUpChoice = isOn;
            RefreshHurryUp();
            _handler.OnSettingsFormChanged(this);
        }
        #endregion

        #region Reading
        /// <summary>The settings as the form shows them, or null with a message when they cannot be used yet.
        /// includeTyping counts the category still being typed.</summary>
        public LobbySettings Read(int maximumPlayers, bool includeTyping, out string error)
        {
            error = null;
            var names = Categories.Values(includeTyping);
            if (names.Count < MINIMUM_CATEGORIES)
            {
                error = "Add at least " + MINIMUM_CATEGORIES + " categories.";
                return null;
            }

            bool infinite = WritingTime.IsInfinite;
            return new LobbySettings
            {
                MaximumPlayers = maximumPlayers,
                Rounds = Rounds.Value,
                WritingSeconds = infinite ? _finiteWritingSeconds : WritingTime.Value,
                WritingTimeInfinite = infinite,
                ReviewSeconds = ReviewTime.Value,
                // Infinite writing time keeps the host's own hurry-up choice for when it is switched off again.
                TickTickEnabled = _hurryUpChoice,
                TickTickSeconds = HurryUpTime.Value,
                MaskVulgarWords = MaskWords.Toggle.isOn,
                Categories = ReadCategories(names)
            };
        }

        // A chip keeps the id, description and examples of the category with its name, so an unchanged category
        // stays the same category.
        private CategorySettings[] ReadCategories(List<string> names)
        {
            var existing = _basis?.Categories ?? Array.Empty<CategorySettings>();
            var used = new HashSet<CategorySettings>();
            var categories = new CategorySettings[names.Count];
            for (int i = 0; i < names.Count; i++)
            {
                CategorySettings previous = null;
                foreach (var category in existing)
                {
                    bool sameName = string.Equals(category.Name, names[i], StringComparison.OrdinalIgnoreCase);
                    if (!sameName || used.Contains(category)) continue;
                    previous = category;
                    break;
                }

                if (previous != null) used.Add(previous);
                categories[i] = new CategorySettings
                {
                    Id = previous?.Id ?? string.Empty,
                    Name = names[i],
                    Description = previous?.Description ?? string.Empty,
                    Examples = previous?.Examples ?? string.Empty
                };
            }
            return categories;
        }
        #endregion
    }
}
