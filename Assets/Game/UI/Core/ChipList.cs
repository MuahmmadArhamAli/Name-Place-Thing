using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: a list of short texts shown as chips. Each chip has an × that removes it; the + chip opens a
    /// text field that adds one. Enter adds the chip and keeps the field open for the next; closing the keyboard adds
    /// what was typed. The text still being typed counts as a value (Values), so nothing waits for Enter.
    /// Used for the settings categories and for each category's answers on the writing screen.
    /// </summary>
    public sealed class ChipList : MonoBehaviour
    {
        private static readonly Color INVALID_COLOR = new Color32(255, 196, 196, 255);

        [SerializeField] private RectTransform ChipTemplate;
        [SerializeField] private Button AddButton;
        [SerializeField] private GameInputField AddField;
        [SerializeField] private int MaxItems;
        [SerializeField] private int MaxLength = 40;

        private readonly List<string> _items = new();
        private readonly List<RectTransform> _chips = new();
        private IChipListHandler _handler;
        private Color _chipColor;
        private bool _editable = true;
        private bool _fieldOpen;
        private bool _reopenField;
        private bool _closePending;
        private Predicate<string> _isValid;

        public IReadOnlyList<string> Items => _items;
        public string PendingText => AddField.text.Trim();
        public bool IsTyping => AddField.isFocused;
        public GameInputField Field => AddField;

        public void Initialize(IChipListHandler handler)
        {
            _handler = handler;
            _chipColor = Background(ChipTemplate).color;
            ChipTemplate.gameObject.SetActive(false);
            AddField.characterLimit = MaxLength;
            AddField.lineType = TMP_InputField.LineType.SingleLine;
            AddButton.onClick.AddListener(OpenField);
            AddField.onValueChanged.AddListener(_ => _handler.OnChipsChanged(this, true));
            AddField.onSubmit.AddListener(_ => SubmitField());
            AddField.onEndEdit.AddListener(_ => _closePending = true);
            CloseField();
        }

        public void SetLimits(int maxItems, int maxLength)
        {
            MaxItems = maxItems;
            MaxLength = maxLength;
            AddField.characterLimit = maxLength;
        }

        #region Values
        /// <summary>The chips, plus the text being typed when includeTyping is set and it could be added as a chip
        /// (a repeat, or one too many, is left out).</summary>
        public List<string> Values(bool includeTyping = true)
        {
            var values = new List<string>(_items);
            string pending = PendingText;
            if (includeTyping && CanAdd(pending)) values.Add(pending);
            return values;
        }

        /// <summary>Adds the text being typed as a chip now (for example before the host starts the match).</summary>
        public void CommitTyping()
        {
            if (CommitPending()) _handler.OnChipsChanged(this, false);
        }

        /// <summary>Shows these chips. The text being typed is kept.</summary>
        public void SetItems(IReadOnlyList<string> items)
        {
            if (SameItems(items)) return;

            _items.Clear();
            foreach (var item in items)
            {
                string trimmed = item?.Trim() ?? string.Empty;
                if (trimmed.Length > 0) _items.Add(trimmed);
            }
            RebuildChips();
        }

        /// <summary>Colours the chips the check says are wrong (for example an answer with the wrong first letter).</summary>
        public void SetValidity(Predicate<string> isValid)
        {
            _isValid = isValid;
            RefreshChipColors();
        }

        private bool SameItems(IReadOnlyList<string> items)
        {
            int count = 0;
            foreach (var item in items)
            {
                string trimmed = item?.Trim() ?? string.Empty;
                if (trimmed.Length == 0) continue;
                if (count >= _items.Count || _items[count] != trimmed) return false;
                count++;
            }
            return count == _items.Count;
        }

        private bool CanAdd(string text)
        {
            if (text.Length == 0) return false;
            if (MaxItems > 0 && _items.Count >= MaxItems) return false;
            foreach (var item in _items)
                if (string.Equals(item, text, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        private void Remove(RectTransform chip)
        {
            int index = _chips.IndexOf(chip);
            if (index < 0 || !_editable) return;

            _items.RemoveAt(index);
            RebuildChips();
            _handler.OnChipsChanged(this, false);
        }
        #endregion

        #region Editing
        public void SetEditable(bool editable)
        {
            if (_editable == editable) return;

            _editable = editable;
            if (!editable)
            {
                // What was typed is already part of Values, so keeping it as a chip changes nothing. Text that cannot
                // be a chip (a repeat) is dropped, so a hidden field never holds a value.
                CommitPending();
                AddField.ReplaceText(string.Empty);
                CloseField();
            }
            AddButton.gameObject.SetActive(editable && !_fieldOpen);
            foreach (var chip in _chips) SetRemoveVisible(chip, editable);
        }

        private void OpenField()
        {
            if (!_editable) return;

            _fieldOpen = true;
            AddButton.gameObject.SetActive(false);
            AddField.gameObject.SetActive(true);
            AddField.ActivateInputField();
            EventSystem.current?.SetSelectedGameObject(AddField.gameObject);
        }

        private void SubmitField()
        {
            bool added = CommitPending();
            if (added) _handler.OnChipsChanged(this, false);
            // Enter adds the chip and keeps the field open for the next one; Enter on an empty field just closes it.
            _reopenField = _editable && added;
        }

        // Adds the typed text as a chip. True when a chip was added.
        private bool CommitPending()
        {
            string text = PendingText;
            if (!CanAdd(text)) return false;

            _items.Add(text);
            AddField.ReplaceText(string.Empty);
            RebuildChips();
            return true;
        }

        private void CloseField()
        {
            _fieldOpen = false;
            _closePending = false;
            _reopenField = false;
            if (AddField.isFocused) AddField.DeactivateInputField();
            AddField.gameObject.SetActive(false);
            AddButton.gameObject.SetActive(_editable);
        }

        // The keyboard closes during the field's own update, and a phone keyboard's Back may restore the typed text
        // only afterwards (GameInputField), so the field is read one frame later.
        private void LateUpdate()
        {
            if (_reopenField)
            {
                _reopenField = false;
                _closePending = false;
                if (_fieldOpen && _editable) AddField.ActivateInputField();
                return;
            }

            if (!_closePending || AddField.isFocused) return;
            // Closing the keyboard by tapping a button (a chip's ×, Host, Start) must not move or rebuild the chips
            // under the finger before that tap lands, so the chip is added once the finger is lifted.
            var pointer = Pointer.current;
            if (pointer != null && pointer.press.isPressed) return;

            _closePending = false;
            bool added = CommitPending();
            // A rejected text (a repeat, or too many chips) stays in the open field so it is not lost.
            if (PendingText.Length == 0) CloseField();
            if (added) _handler.OnChipsChanged(this, false);
        }
        #endregion

        #region Chips
        private void RebuildChips()
        {
            foreach (var chip in _chips)
            {
                chip.gameObject.SetActive(false);
                Destroy(chip.gameObject);
            }
            _chips.Clear();

            int addIndex = AddButton.transform.GetSiblingIndex();
            foreach (var item in _items)
            {
                var chip = Instantiate(ChipTemplate, ChipTemplate.parent);
                chip.name = "Chip";
                chip.SetSiblingIndex(addIndex++);
                var label = chip.Find("Label").GetComponent<TMP_Text>();
                label.text = item.Replace("<", "‹");
                var remove = chip.Find("Remove").GetComponent<Button>();
                remove.onClick.AddListener(() => Remove(chip));
                SetRemoveVisible(chip, _editable);
                chip.gameObject.SetActive(true);
                _chips.Add(chip);
            }
            RefreshChipColors();
        }

        private void RefreshChipColors()
        {
            for (int i = 0; i < _chips.Count; i++)
            {
                bool valid = _isValid == null || _isValid(_items[i]);
                Background(_chips[i]).color = valid ? _chipColor : INVALID_COLOR;
            }
        }

        private static Image Background(RectTransform chip)
        {
            return chip.Find("Background").GetComponent<Image>();
        }

        private static void SetRemoveVisible(RectTransform chip, bool visible)
        {
            chip.Find("Remove").gameObject.SetActive(visible);
        }
        #endregion
    }
}
