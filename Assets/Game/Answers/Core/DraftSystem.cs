using System;
using System.Collections.Generic;
namespace NamePlaceThing.Answers
{
    // Local owner's text remains intact even when the authoritative server rejects it.
    public sealed class DraftSystem
    {
        private readonly IAnswersHandler _handler;
        private readonly Dictionary<string, LocalDraft> _drafts = new(StringComparer.Ordinal);
        private int _round;
        private string _letter;
        private bool _canEdit;
        private bool _locked;
        private bool _doneRequested;
        private double _nextSend;
        public DraftSystem(IAnswersHandler handler) { _handler = handler; }
        #region Presentation and edits
        public void Configure(int round, string letter, IEnumerable<string> categories, bool canEdit, bool locked)
        {
            if (_round != round)
            {
                _drafts.Clear(); _round = round; _letter = letter; _doneRequested = false;
                foreach (var category in categories) _drafts.Add(category, new LocalDraft());
            }
            _canEdit = canEdit; _locked = locked;
            if (locked) _doneRequested = false;
        }
        public void Edit(string category, string text, double now)
        {
            if (!_canEdit || !_drafts.TryGetValue(category, out var draft)) return;
            draft.Text = text ?? string.Empty; draft.Version++; draft.EditedAt = now; draft.Error = null;
            draft.NeedsCorrection = !AnswerParser.TryParse(draft.Text, _letter, out _, out draft.Error);
            if (draft.NeedsCorrection) _doneRequested = false;
            _handler.OnDraftsChanged();
        }
        public DraftPresentation[] Present()
        {
            var result = new List<DraftPresentation>();
            foreach (var pair in _drafts)
            {
                var draft = pair.Value;
                bool unsaved = draft.SavedVersion != draft.Version;
                bool retry = _canEdit && draft.Error != null && !draft.NeedsCorrection;
                string status = draft.Error;
                if (_locked && unsaved)
                    status = "Unsaved when Writing locked. Review uses the last saved version, if any.";
                else if (status == null)
                    status = unsaved ? "Pending save" : "Saved";
                else if (retry)
                    status += " Use Retry Draft Saves or edit the text.";
                result.Add(new DraftPresentation(pair.Key, draft.Text, status, _canEdit,
                    draft.NeedsCorrection, retry, unsaved));
            }
            return result.ToArray();
        }
        public void RequestDone()
        {
            if (!_canEdit) return;
            foreach (var draft in _drafts.Values)
                if (draft.Error != null) return;
            _doneRequested = true;
        }
        #endregion
        #region Synchronization
        public void Suspend()
        {
            _canEdit = false;
            _doneRequested = false;
            foreach (var draft in _drafts.Values)
            {
                // A commit may have reached the server before its acknowledgement was lost.
                if (draft.Version != draft.SavedVersion) draft.Version++;
                draft.Waiting = false;
                draft.Sending = null;
            }
        }

        public void Tick(double now)
        {
            if (!_canEdit || _locked) return;
            foreach (var pair in _drafts)
            {
                var draft = pair.Value;
                if (draft.Waiting && now - draft.SentAt > 10)
                {
                    draft.Waiting = false;
                    draft.Sending = null;
                    if (draft.SendingVersion == draft.Version)
                    {
                        draft.Error = "Save acknowledgement timed out.";
                        _doneRequested = false;
                        _handler.OnDraftsChanged();
                    }
                }
                if (draft.Error != null) { _doneRequested = false; continue; }
                if (draft.Waiting || draft.SavedVersion == draft.Version || now < _nextSend) continue;
                if (!_doneRequested && now - draft.EditedAt < AnswerParser.DEBOUNCE_SECONDS) continue;
                if (draft.Sending == null || draft.SendingVersion != draft.Version)
                { draft.Sending = draft.Text; draft.SendingVersion = draft.Version; draft.Offset = 0; }
                var text = AnswerParser.Slice(draft.Sending, draft.Offset);
                var chunk = new DraftChunk { Round = _round, CategoryId = pair.Key, Version = draft.SendingVersion,
                    Offset = draft.Offset, Text = text, Final = draft.Offset + text.Length == draft.Sending.Length };
                draft.Waiting = true; draft.SentAt = now; _nextSend = now + AnswerParser.SEND_INTERVAL;
                _handler.SendDraftChunk(chunk);
                return;
            }
            if (!_doneRequested) return;
            foreach (var draft in _drafts.Values) if (draft.SavedVersion != draft.Version || draft.Waiting) return;
            _doneRequested = false; _handler.SendAcknowledgedDone();
        }
        public void Acknowledge(DraftAcknowledgement ack)
        {
            if (ack == null || ack.CategoryId == null || ack.Round != _round || !_drafts.TryGetValue(ack.CategoryId, out var draft) || ack.Version != draft.SendingVersion || !draft.Waiting) return;
            draft.Waiting = false;
            if (_locked)
            {
                // An acknowledgement can arrive after the lock snapshot for a write committed before lock.
                if (ack.Committed && string.IsNullOrEmpty(ack.Error)) draft.SavedVersion = ack.Version;
                draft.Sending = null;
                _handler.OnDraftsChanged();
                return;
            }
            if (!string.IsNullOrEmpty(ack.Error))
            {
                if (ack.Version == draft.Version)
                {
                    draft.Error = ack.Error;
                    _doneRequested = false;
                }
                draft.Sending = null;
            }
            else if (ack.Committed)
            { draft.SavedVersion = ack.Version; draft.Sending = null; }
            else draft.Offset = ack.NextOffset;
            _handler.OnDraftsChanged();
        }
        public void Retry(string category)
        {
            if (!_canEdit || !_drafts.TryGetValue(category, out var draft) ||
                draft.Error == null || draft.NeedsCorrection) return;
            draft.Version++;
            draft.Error = null;
            draft.Sending = null;
            draft.Waiting = false;
            _handler.OnDraftsChanged();
        }
        #endregion
    }
}
