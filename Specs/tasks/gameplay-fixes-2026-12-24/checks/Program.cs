using NamePlaceThing.Answers;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;

// Checks for the 2026-12-24 gameplay rule fixes. Compiles the real sources; no Unity, no network.
var passed = 0;
var failed = new List<string>();
void Check(bool ok, string name)
{
    if (ok) passed++;
    else failed.Add(name);
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
}

DraftChunk Chunk(long version, string text, string category = "name", int round = 1) =>
    new() { Round = round, CategoryId = category, Version = version, Text = text, Final = true, Offset = 0 };

// ---------- M2 (request 13): any characters after the first letter ----------
Check(AnswerParser.TryParse("V123 €!?\nvé😀", "V", out var free, out _) && free.Length == 2, "M2 any characters after the round letter are accepted");
Check(!AnswerParser.TryParse("1Victor", "V", out _, out _), "M2 first character must still be the round letter");

// ---------- M3: one bad line no longer loses the category ----------
var valid = AnswerParser.ParseValidLines("Victor\nbadline", "V", out var lineError);
Check(valid.SequenceEqual(new[] { "Victor" }), "M3 parser keeps the valid lines");
Check(lineError == "Line 2 must begin with V.", "M3 parser still names the bad line: " + lineError);
AnswerParser.ParseValidLines("x\nVera\ny\nz", "V", out var manyErrors);
Check(manyErrors.StartsWith("Line 1 must begin with V.") && manyErrors.Contains("2 more line(s)"), "M3 parser counts further bad lines: " + manyErrors);
AnswerParser.ParseValidLines("Vera\n" + new string('V', 257), "V", out var longError);
Check(longError != null && longError.Contains("256"), "M3 over-long line is reported and dropped");
Check(!AnswerParser.TryParse("Victor\nbadline", "V", out _, out _), "M3 TryParse still reports the category as invalid");

var server = new AnswerSystem(1, "V", new[] { "name", "place" });
var ack = server.Receive("ben", Chunk(1, "Victor\nbadline"), true, 0);
Check(ack.Committed && ack.Error == "Line 2 must begin with V.", "M3 server commits the valid lines and returns the line error");
ack = server.Receive("ben", Chunk(1, "Vienna"), true, 0.2);
Check(!ack.Committed && ack.Error != null, "M3 stale version after a partial commit is still rejected");
server.Receive("ben", Chunk(1, "Venice", "place"), true, 0.3);
server.Lock();
var locked = server.CopyLockedAnswers();
Check(locked["ben"]["name"].SequenceEqual(new[] { "Victor" }), "M3 locked category keeps Victor instead of being empty");
Check(locked["ben"]["place"].SequenceEqual(new[] { "Venice" }), "M3 other categories unaffected");

var fixedServer = new AnswerSystem(1, "V", new[] { "name" });
fixedServer.Receive("ben", Chunk(1, "Victor\nbadline"), true, 0);
var fixedAck = fixedServer.Receive("ben", Chunk(2, "Victor\nVera"), true, 0.2);
fixedServer.Lock();
Check(fixedAck.Committed && fixedAck.Error == null && fixedServer.CopyLockedAnswers()["ben"]["name"].Length == 2,
    "M3 a corrected version replaces the partial one");

// Client side: the bad draft is still sent, Done stays blocked, and the player sees why.
var handler = new Handler();
var drafts = new DraftSystem(handler);
drafts.Configure(1, "V", new[] { "name" }, true, false);
drafts.Edit("name", "Victor\nbadline", 0);
var shown = drafts.Present()[0];
Check(shown.NeedsCorrection && shown.Status.Contains("Line 2 must begin with V.") && shown.Status.Contains("only lines starting with V count"),
    "M3 player sees the bad line and what counts: " + shown.Status);
drafts.RequestDone();
drafts.Tick(1);
Check(handler.Sent.Count == 1 && handler.Sent[0].Text == "Victor\nbadline", "M3 draft with a bad line is still sent to the server");
Check(!handler.Done, "M3 Done is not sent while a line is invalid");
drafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 1, Committed = true, Error = "Line 2 must begin with V." });
shown = drafts.Present()[0];
Check(!shown.HasUnsavedChanges && shown.NeedsCorrection && !shown.CanRetry, "M3 partial commit counts as saved but still needs correction");
drafts.Tick(2);
Check(handler.Sent.Count == 1, "M3 a saved partial draft is not re-sent in a loop");
drafts.Configure(1, "V", new[] { "name" }, false, true);
shown = drafts.Present()[0];
Check(shown.Status.StartsWith("Writing locked with lines to fix"), "M3 locked status explains only valid lines were kept: " + shown.Status);

// A transport failure on a draft with bad lines falls back to Retry rather than re-sending forever.
var retryHandler = new Handler();
var retryDrafts = new DraftSystem(retryHandler);
retryDrafts.Configure(1, "V", new[] { "name" }, true, false);
retryDrafts.Edit("name", "Victor\nbadline", 0);
retryDrafts.Tick(1);
retryDrafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 1, Error = "Saving too quickly." });
retryDrafts.Tick(2);
Check(retryHandler.Sent.Count == 1 && retryDrafts.Present()[0].CanRetry, "M3 transport error waits for Retry");
retryDrafts.Retry("name");
retryDrafts.Tick(3);
Check(retryHandler.Sent.Count == 2, "M3 Retry sends the draft again");
retryDrafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 2, Committed = true, Error = "Line 2 must begin with V." });
Check(retryDrafts.Present()[0].NeedsCorrection, "M3 line error comes back after the retried commit");

// Fixing the line clears the block and lets Done through.
drafts = new DraftSystem(handler = new Handler());
drafts.Configure(1, "V", new[] { "name" }, true, false);
drafts.Edit("name", "Victor\nbadline", 0);
drafts.Edit("name", "Victor\nVera", 0.1);
drafts.RequestDone();
drafts.Tick(0.2);
drafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 2, Committed = true });
drafts.Tick(0.4);
Check(handler.Done, "M3 Done goes through once the line is fixed");

// ---------- N8: unmarking Done withdraws a Done still waiting on saves ----------
handler = new Handler();
drafts = new DraftSystem(handler);
drafts.Configure(1, "E", new[] { "place" }, true, false);
drafts.Edit("place", "Egypt", 0);
drafts.RequestDone();
drafts.CancelDone();
drafts.Edit("place", "Estonia", 0.01);
drafts.Tick(0.5);
drafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "place", Version = 2, Committed = true });
drafts.Tick(0.7);
Check(!handler.Done, "N8 Done(true), Done(false), edit: the withdrawn Done is not sent");
Check(handler.Sent.Count == 1 && handler.Sent[0].Text == "Estonia", "N8 the edit is still saved normally");
var n8Rules = new RoundRules(new LobbySettings { EditAfterDone = false }, count => 0);
n8Rules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava" }, 0);
n8Rules.SetDone(1, true, 10, out _);
Check(!n8Rules.CanEdit(1, 11), "N8 server refuses edits after Done when edit-after-Done is off");

// ---------- N9: text typed during the round intro is kept and sent when writing opens ----------
handler = new Handler();
drafts = new DraftSystem(handler);
drafts.Configure(1, "A", new[] { "name" }, true, false);
drafts.SetWritingOpen(false);
drafts.Edit("name", "Ava", 0);
drafts.Tick(1);
Check(handler.Sent.Count == 0, "N9 nothing is sent before writing opens");
Check(drafts.Present()[0].Status == "Saves when writing opens", "N9 status says it will save: " + drafts.Present()[0].Status);
drafts.SetWritingOpen(true);
drafts.Tick(2);
Check(handler.Sent.Count == 1 && handler.Sent[0].Text == "Ava", "N9 intro text is sent once writing opens");
// Follow-up (2026-12-24 retest R6): the client's clock opened writing just before the host's.
drafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 1,
    Error = AnswerParser.WRITING_NOT_STARTED });
var n9Present = drafts.Present()[0];
Check(!n9Present.CanRetry && n9Present.Status == "Pending save", "N9 a 'not started' refusal is no error: " + n9Present.Status);
drafts.Tick(2.2);
Check(handler.Sent.Count == 1, "N9 the refused draft waits before it is sent again");
drafts.Tick(2.6);
Check(handler.Sent.Count == 2 && handler.Sent[1].Text == "Ava", "N9 the refused draft is sent again on its own");
drafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = 1, Committed = true });
Check(drafts.Present()[0].Status == "Saved", "N9 the resent draft saves");

// ---------- R1 (2026-12-24 retest): a returning player joins the round that is open ----------
var r1Rules = new RoundRules(new LobbySettings { WritingSeconds = 120 }, count => 0);
r1Rules.BeginNextRound(new Dictionary<ulong, string> { [1] = "hana", [2] = "ava" }, 0);
Check(r1Rules.RestoreParticipant(1, 9, 9, "cid", false, false, 0, 2), "R1 a returner joins during the round intro");
Check(r1Rules.CanEdit(9, 10) && r1Rules.Snapshot().Participants.Length == 3, "R1 the returner can write once writing opens");
Check(!r1Rules.RestoreParticipant(1, 10, 10, "cid", false, false, 0, 11), "R1 one identity gets one seat");
var r1Late = new RoundRules(new LobbySettings { WritingSeconds = 20 }, count => 0);
r1Late.BeginNextRound(new Dictionary<ulong, string> { [1] = "hana", [2] = "ava" }, 0);
Check(!r1Late.RestoreParticipant(1, 9, 9, "cid", false, false, 0, 30), "R1 no seat once writing has locked");

// ---------- N7: a refused unmark says why ----------
var tickSettings = new LobbySettings { TickTickEnabled = true, EditAfterDone = true, WritingSeconds = 60, TickTickSeconds = 15 };
var tickRules = new RoundRules(tickSettings, count => 0);
tickRules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava" }, 0);
tickRules.SetDone(1, true, 10, out _);
tickRules.SetDone(2, true, 11, out _);
tickRules.Advance(64);
var refused = !tickRules.SetDone(1, false, 65, out var triggerError);
Check(refused && triggerError.Contains("countdown"), "N7 trigger's unmark is refused with the reason: " + triggerError);
Check(tickRules.SetDone(2, false, 66, out _), "N7 other Done players may still unmark during tick-tick");
var basicRules = new RoundRules(new LobbySettings { EditAfterDone = false }, count => 0);
basicRules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava" }, 0);
basicRules.SetDone(1, true, 10, out _);
refused = !basicRules.SetDone(1, false, 11, out var offError);
Check(refused && offError.Contains("Editing after Done is off"), "N7 edit-after-Done off gives its own reason: " + offError);

// ---------- Low 3: an empty category closes quickly ----------
var categories = new[] { "name", "animal" };
var answers = new Dictionary<string, Dictionary<string, string[]>>
{
    ["ava"] = new() { ["name"] = new[] { "Anna" } },
    ["ben"] = new() { ["name"] = new[] { "Adam" } },
};
var eligible = new Dictionary<ulong, string> { [1] = "ava", [2] = "ben" };
var review = new ReviewSystem(1, categories, answers, eligible, eligible);
review.OpenNext(100, 60);
Check(review.Deadline == 160, "Low 3 a category with answers keeps the full review time");
review.SetDone(1, 1, "name", true, 101, out _);
review.SetDone(2, 1, "name", true, 101, out _);
Check(review.Lock(101) != null, "Low 3 first category locks");
review.OpenNext(101, 60);
Check(review.Deadline == 101 + ReviewSystem.EMPTY_CATEGORY_SECONDS, "Low 3 an empty category closes after " + ReviewSystem.EMPTY_CATEGORY_SECONDS + " s, not 60 s");
Check(!review.ShouldLock(102) && review.ShouldLock(104), "Low 3 empty category is shown briefly, then locks");
var shortReview = new ReviewSystem(1, new[] { "animal" }, answers, eligible, eligible);
shortReview.OpenNext(0, 2);
Check(shortReview.Deadline == 2, "Low 3 a review time shorter than the notice is kept");

// ---------- Low 8: each player keeps their own spelling of a shared answer ----------
var scoring = new ScoringSystem();
var shared = new LockedCategoryResult(1, "name", new[]
{
    new LockedReviewAnswer("a1", "ava", "victor", true),
    new LockedReviewAnswer("b1", "ben", "VICTOR", true),
    new LockedReviewAnswer("c1", "cid", "Victor", true),
});
var score = scoring.ScoreLockedCategory(shared, new[] { "ava", "ben", "cid" });
var spellings = score.Awards.ToDictionary(award => award.Identity, award => award.SelectedAnswer);
Check(spellings["ava"] == "victor" && spellings["ben"] == "VICTOR" && spellings["cid"] == "Victor",
    "Low 8 shared answer shown in each player's own capitalisation");
Check(score.Awards.All(award => award.Points == 5), "Low 8 shared answer still scores 5 each");
var mixed = new LockedCategoryResult(1, "place", new[]
{
    new LockedReviewAnswer("a1", "ava", "vienna", true),
    new LockedReviewAnswer("a2", "ava", "Venice", true),
    new LockedReviewAnswer("b1", "ben", "VIENNA", true),
});
var mixedScore = scoring.ScoreLockedCategory(mixed, new[] { "ava", "ben" });
var mixedAwards = mixedScore.Awards.ToDictionary(award => award.Identity);
Check(mixedAwards["ava"].SelectedAnswer == "Venice" && mixedAwards["ava"].Points == 10 &&
      mixedAwards["ben"].SelectedAnswer == "VIENNA" && mixedAwards["ben"].Points == 10, "Low 8 optimiser still maximises the group total");

var forward = scoring.ScoreLockedCategory(new LockedCategoryResult(1, "animal", new[]
{
    new LockedReviewAnswer("a1", "ava", "vole", true),
    new LockedReviewAnswer("a2", "ava", "Vole", true),
}), new[] { "ava" });
var backward = scoring.ScoreLockedCategory(new LockedCategoryResult(1, "thing", new[]
{
    new LockedReviewAnswer("a2", "ava", "Vole", true),
    new LockedReviewAnswer("a1", "ava", "vole", true),
}), new[] { "ava" });
Check(forward.Awards[0].SelectedAnswer == "Vole" && backward.Awards[0].SelectedAnswer == "Vole",
    "Low 8 a player's own case variants resolve the same way in any order");

// ---------- Request 14: the 2-minute hold keeps R1 and M1 returns working ----------
// A writer who is Done and locked drops at 20 s; its slot is held 120 s and still gives back Done and the lock (M1).
var holdSettings = new LobbySettings { Rounds = 3, WritingSeconds = 600, TickTickEnabled = false, TickTickSeconds = 10 };
var holdRules = new RoundRules(holdSettings, count => 0);
holdRules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ava", [2] = "ben", [3] = "cid" }, 0);
var holdWriting = RoundRules.ROUND_INTRO_SECONDS + 1;
holdRules.Advance(holdWriting);
var benSlot = new RoundReturnSlot(2, 1, MatchPhase.Ongoing, null, SeatHolds.HoldUntil(true, holdWriting), true, true, holdWriting);
holdRules.RemoveParticipant(2, holdWriting);
var holdReturn = holdWriting + 110;
Check(SeatHolds.IsHeld(benSlot, holdReturn), "R14 the seat is still held 110 s after the drop");
Check(!SeatHolds.IsHeld(benSlot, holdWriting + 120), "R14 the hold ends 120 s after the drop");
Check(holdRules.RestoreParticipant(benSlot.Round, benSlot.ClientId, 12, "ben", benSlot.WritingLocked, benSlot.WritingDone, benSlot.DoneAt, holdReturn),
    "R14 a return inside the hold gets its seat back");
var benBack = holdRules.Snapshot().Participants.FirstOrDefault(participant => participant.ClientId == 12);
Check(benBack != null && benBack.Done && benBack.IsWritingLocked, "R14 the return keeps Done and the writing lock (M1)");
var leftSlot = new RoundReturnSlot(3, 1, MatchPhase.Ongoing, null, SeatHolds.HoldUntil(false, holdWriting), false, false, 0);
Check(!SeatHolds.IsHeld(leftSlot, holdWriting), "R14 a voluntary leave holds no seat");

// ---------- Low 16: absent sections are null again after a JsonUtility round-trip ----------
// JsonUtility (not available outside Unity) turns a null section into a default object; build that shape directly.
var roundTripped = new LobbySnapshot { Round = new RoundSnapshot(), Review = new ReviewSnapshot() };
roundTripped.ClearEmptySections();
Check(roundTripped.Round == null && roundTripped.Review == null, "Low 16 default Round and Review become null");
var live = new LobbySnapshot { Round = new RoundSnapshot { Number = 2 }, Review = new ReviewSnapshot { Round = 2, CategoryId = "name" } };
live.ClearEmptySections();
Check(live.Round != null && live.Review != null, "Low 16 real Round and Review are kept");

Console.WriteLine();
Console.WriteLine(passed + " passed, " + failed.Count + " failed.");
return failed.Count == 0 ? 0 : 1;

sealed class Handler : IAnswersHandler
{
    public readonly List<DraftChunk> Sent = new();
    public bool Done;
    public void SendDraftChunk(DraftChunk chunk) { Sent.Add(chunk); }
    public void SendAcknowledgedDone() { Done = true; }
    public void OnDraftsChanged() { }
}
