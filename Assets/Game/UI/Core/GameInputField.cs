using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// The game's text field (request 15, group B). Every text field in the game uses it, so new screens get the same
    /// phone behaviour: it opens only on a deliberate tap, drags scroll the list behind it, Backspace removes one
    /// character, closing the keyboard (Back, Done, tapping elsewhere) keeps what was typed, and the in-game caret shows.
    /// </summary>
    public class GameInputField : TMP_InputField, IInitializePotentialDragHandler
    {
        private const int CARET_WIDTH = 3;
        private const float CARET_BLINK_RATE = 1.2f;

        private bool _pressPending;
        private bool _passDragToParent;
        private string _openedText;
        private string _liveText;

        protected override void Awake()
        {
            base.Awake();
            ApplyPhoneDefaults();
        }

        #region Phone defaults
        /// <summary>Sets the options the phone fixes depend on. The scene converter also calls it so they are saved.</summary>
        public void ApplyPhoneDefaults()
        {
            // The native Android/iOS input box hides the game's caret (TMP draws no caret while it shows).
            shouldHideMobileInput = true;
            // With select-all on focus the first Backspace (or letter) replaced the whole text on a phone.
            onFocusSelectAll = false;
            // Back and Escape cancel the keyboard; that must keep the text instead of restoring the text from before.
            restoreOriginalTextOnEscape = false;
            caretWidth = CARET_WIDTH;
            caretBlinkRate = CARET_BLINK_RATE;
        }
        #endregion

        #region Text from code
        /// <summary>
        /// Replaces the text without a value change event, also inside an open phone keyboard, so its old text cannot
        /// come back on the next keystroke (for example the chat box cleared after Send).
        /// </summary>
        public void ReplaceText(string value)
        {
            string safeValue = value ?? string.Empty;
            SetTextWithoutNotify(safeValue);
            _liveText = safeValue;
            var keyboard = touchScreenKeyboard;
            if (keyboard != null && keyboard.active) keyboard.text = safeValue;
        }
        #endregion

        #region Tap to open
        public override void OnPointerDown(PointerEventData eventData)
        {
            // Each press starts a new gesture, even if the last drag never got its end event.
            _passDragToParent = false;

            // An open field handles the press itself (caret placement and selection).
            if (isFocused)
            {
                base.OnPointerDown(eventData);
                return;
            }

            // A closed field waits for the click: a press that turns into a drag scrolls the list and never opens it.
            _pressPending = eventData.button == PointerEventData.InputButton.Left;
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (isFocused)
            {
                base.OnPointerClick(eventData);
                return;
            }

            bool deliberateTap = _pressPending && !eventData.dragging && !_passDragToParent;
            _pressPending = false;
            if (!deliberateTap || !IsActive() || !IsInteractable()) return;

            // The base press selects this field, opens it and puts the caret where the finger is.
            base.OnPointerDown(eventData);
            base.OnPointerUp(eventData);
            base.OnPointerClick(eventData);
        }
        #endregion

        #region Drag passing
        public void OnInitializePotentialDrag(PointerEventData eventData)
        {
            PassToParent(eventData, ExecuteEvents.initializePotentialDrag);
        }

        public override void OnBeginDrag(PointerEventData eventData)
        {
            // A closed field, or one edited through a phone keyboard, has no text selection to drag.
            _passDragToParent = !isFocused || touchScreenKeyboard != null;
            _pressPending = false;
            if (!_passDragToParent)
            {
                base.OnBeginDrag(eventData);
                return;
            }

            PassToParent(eventData, ExecuteEvents.beginDragHandler);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (!_passDragToParent)
            {
                base.OnDrag(eventData);
                return;
            }

            PassToParent(eventData, ExecuteEvents.dragHandler);
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (!_passDragToParent)
            {
                base.OnEndDrag(eventData);
                return;
            }

            PassToParent(eventData, ExecuteEvents.endDragHandler);
            _passDragToParent = false;
        }

        private void PassToParent<T>(PointerEventData eventData, ExecuteEvents.EventFunction<T> handler)
            where T : IEventSystemHandler
        {
            var parent = transform.parent;
            if (parent == null) return;

            ExecuteEvents.ExecuteHierarchy(parent.gameObject, eventData, handler);
        }
        #endregion

        #region Keyboard closing
        protected override void LateUpdate()
        {
            bool wasFocused = isFocused;
            if (wasFocused) _liveText = text;

            base.LateUpdate();

            bool isOpen = isFocused;
            if (!wasFocused && isOpen)
            {
                _openedText = text;
                _liveText = text;
                return;
            }

            if (wasFocused && !isOpen) KeepTypedTextAfterCancel();
        }

        private void KeepTypedTextAfterCancel()
        {
            // Some phone keyboards hand back the text from before editing when Back cancels them.
            bool revertedByCancel = wasCanceled && text == _openedText && _liveText != null && _liveText != _openedText;
            if (revertedByCancel) text = _liveText;
            _openedText = null;
        }
        #endregion
    }
}
