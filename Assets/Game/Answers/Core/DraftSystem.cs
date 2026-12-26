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
        // Request 16 A: drafts the player could edit when the connection was suspended stay editable offline; the
        // edits send once the room is back (the next Configure decides again).
        private bool _editOffline;
        private bool _locked;
        private bool _writingOpen = true;
        private bool _doneRequested;
        private double _nextSend;
        private double _lastTick;
        public DraftSystem(IAnswersHandler handler) { _handler = handler; }
        // True while a Writing Done waits for the answers to save before it is sent.
        public bool IsDoneRequested => _doneRequested;
        #region Presentation and edits
        public void Configure(int round, string letter, IEnumerable<string> categories, bool canEdit, bool locked)
        {
            if (_round != round)
            {
                _drafts.Clear(); _round = round; _letter = letter; _doneRequested = false;
                foreach (var category in categories) _drafts.Add(category, new LocalDraft());
            }
            _canEdit = canEdit; _locked = locked;
            _editOffline = false;
            if (locked) _doneRequested = false;
        }

        // QA N9: text typed during the round intro is kept and sent once the server opens writing.
        public void SetWritingOpen(bool open)
        {
            if (_writingOpen == open) return;
            _writingOpen = open;
            _handler.OnDraftsChanged();
        }

        public void Edit(string category, string text, double now)
        {
            if (!(_canEdit || _editOffline) || !_drafts.TryGetValue(category, out var draft)) return;
            draft.Text = text ?? string.Empty; draft.Version++; draft.EditedAt = now; draft.Error = null;
            AnswerParser.ParseValidLines(draft.Text, _letter, out draft.Error);
            draft.NeedsCorrection = draft.Error != null;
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
                else if (_locked && draft.NeedsCorrection)
                    status = "Writing locked with lines to fix. Only lines starting with " + _letter + " were kept.";
                else if (draft.NeedsCorrection)
                    status += " Until you fix it, only lines starting with " + _letter + " count.";
                else if (status == null && unsaved && !_writingOpen)
                    status = "Saves when writing opens";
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

        // QA N8: unmarking Done must also withdraw a Done that is still waiting for its saves.
        public void CancelDone() { _doneRequested = false; }
        #endregion
        #region Synchronization
        public void Suspend()
        {
            _editOffline = _editOffline || _canEdit && !_locked;
            _canEdit = false;
            _doneRequested = false;
            foreach (var draft in _drafts.Values)
            {
                // A commit may have reached the server before its acknowledgement was lost.
                if (draft.Version != draft.SavedVersion) draft.Version++;
                draft.Waiting = false;
                draft.Sending = null;
                // Request 16 A: a new host restores the last checkpoint, which may predate this player's latest
                // saves, so every draft is sent again once writing reopens. A lost acknowledgement (the old host went
                // quiet) is not this player's problem to Retry: the resend covers it.
                draft.Resend = draft.Text.Length > 0;
                if (draft.Error != null && !draft.NeedsCorrection) draft.Error = null;
            }
        }

        public void Tick(double now)
        {
            _lastTick = now;
            if (!_canEdit || _locked || !_writingOpen) return;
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
                        draft.NeedsCorrection = false;
                        _doneRequested = false;
                        _handler.OnDraftsChanged();
                    }
                }
                if (draft.Error != null) _doneRequested = false;
                // A transport error waits for Retry. A draft with invalid lines is still saved, so its valid lines count.
                if (draft.Error != null && !draft.NeedsCorrection) continue;
                if (draft.Resend && !draft.Waiting)
                {
                    draft.Resend = false;
                    if (draft.SavedVersion == draft.Version) draft.Version++;
                }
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
                if (ack.Committed) draft.SavedVersion = ack.Version;
                draft.Sending = null;
                _handler.OnDraftsChanged();
                return;
            }
            if (ack.Committed)
            {
                // A commit with an error kept only the valid lines; the line error stays until the player fixes it.
                draft.SavedVersion = ack.Version;
                draft.Sending = null;
                if (!string.IsNullOrEmpty(ack.Error) && ack.Version == draft.Version && !draft.NeedsCorrection)
                {
                    draft.Error = ack.Error;
                    draft.NeedsCorrection = true;
                    _doneRequested = false;
                }
            }
            else if (ack.Error == AnswerParser.WRITING_NOT_STARTED)
            {
                // QA N9: this client's clock opened writing a moment before the host's. Nothing is wrong with the
                // text, so it stays unsaved and the next tick sends it again.
                draft.Sending = null;
                _nextSend = Math.Max(_nextSend, _lastTick + AnswerParser.NOT_STARTED_RESEND_SECONDS);
            }
            else if (!string.IsNullOrEmpty(ack.Error))
            {
                if (ack.Version == draft.Version)
                {
                    // A transport error waits for Retry, which re-reports any invalid lines on its commit.
                    draft.Error = ack.Error;
                    draft.NeedsCorrection = false;
                    _doneRequested = false;
                }
                draft.Sending = null;
            }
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
