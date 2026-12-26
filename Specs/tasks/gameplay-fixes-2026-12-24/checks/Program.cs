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
var n8Rules = new RoundRules(new LobbySettings(), count => 0);
n8Rules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava" }, 0);
n8Rules.SetDone(1, true, 10, out _);
Check(!n8Rules.CanEdit(1, 11), "N8 server refuses edits while Done is ticked (request 15)");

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
var tickSettings = new LobbySettings { TickTickEnabled = true, WritingSeconds = 60, TickTickSeconds = 15 };
var tickRules = new RoundRules(tickSettings, count => 0);
tickRules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava", [3] = "cid" }, 0);
tickRules.SetDone(1, true, 10, out _);
tickRules.SetDone(2, true, 11, out _);
var refused = !tickRules.SetDone(1, false, 12, out var triggerError);
Check(refused && triggerError.Contains("hurry-up"), "N7 the hurry-up starter's unmark is refused with the reason: " + triggerError);
Check(tickRules.SetDone(2, false, 13, out _), "N7 other Done players may still unmark during the hurry-up");
var basicRules = new RoundRules(new LobbySettings(), count => 0);
basicRules.BeginNextRound(new Dictionary<ulong, string> { [1] = "ben", [2] = "ava" }, 0);
basicRules.SetDone(1, true, 10, out _);
Check(basicRules.SetDone(1, false, 11, out _) && basicRules.CanEdit(1, 12), "N7 without a hurry-up a Done player may unmark and edit (request 15)");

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

// ---------- Request 15 group A: writing time, hurry-up, Done lock ----------
var three = new Dictionary<ulong, string> { [1] = "ava", [2] = "ben", [3] = "cid" };
var open15 = RoundRules.ROUND_INTRO_SECONDS;
var infinite = new LobbySettings { WritingTimeInfinite = true, TickTickEnabled = false, TickTickSeconds = 15 };
Check(infinite.HasHurryUp, "R15 infinite writing time forces the hurry-up on");
var infiniteRules = new RoundRules(infinite, count => 0);
infiniteRules.BeginNextRound(three, 0);
var infiniteState = infiniteRules.Snapshot();
Check(!infiniteState.HasDeadline && !infiniteState.HasWritingDeadline && infiniteState.Stage == WritingStage.Open,
    "R15 infinite writing time has no deadline");
infiniteRules.Advance(100000);
Check(infiniteRules.Snapshot().Stage == WritingStage.Open && infiniteRules.CanEdit(2, 100000), "R15 infinite writing stays open for hours");
infiniteRules.SetDone(1, true, 100000, out _);
infiniteState = infiniteRules.Snapshot();
Check(infiniteState.Stage == WritingStage.HurryUp && infiniteState.HasDeadline && infiniteState.Deadline == 100015 &&
    infiniteState.HurryUpStartedAt == 100000 && infiniteState.TriggerClientId == 1, "R15 the first Done starts the hurry-up in infinite mode");
infiniteRules.Advance(100015);
Check(infiniteRules.Snapshot().LockReason == WritingLockReason.HurryUpDeadline, "R15 infinite mode ends at the hurry-up deadline");

var hurry = new LobbySettings { WritingSeconds = 60, TickTickEnabled = true, TickTickSeconds = 15 };
var early = new RoundRules(hurry, count => 0);
early.BeginNextRound(three, 0);
early.SetDone(2, true, 10, out _);
var earlyState = early.Snapshot();
Check(earlyState.Stage == WritingStage.HurryUp && earlyState.Deadline == 25 && earlyState.WritingDeadline == open15 + 60,
    "R15 the first Done starts the hurry-up at once, with writing time left: " + earlyState.Deadline);
early.Advance(24.9);
Check(early.Snapshot().Stage == WritingStage.HurryUp, "R15 writing stays open until the hurry-up ends");
early.Advance(25);
Check(early.Snapshot().LockReason == WritingLockReason.HurryUpDeadline, "R15 writing ends at the hurry-up end when it comes first");
var late = new RoundRules(hurry, count => 0);
late.BeginNextRound(three, 0);
late.SetDone(2, true, 55, out _);
Check(late.Snapshot().Deadline == open15 + 60, "R15 the writing deadline wins when it comes first");
late.Advance(open15 + 60);
Check(late.Snapshot().LockReason == WritingLockReason.WritingDeadline, "R15 the lock names the writing deadline");

var noHurry = new RoundRules(new LobbySettings { WritingSeconds = 60 }, count => 0);
noHurry.BeginNextRound(three, 0);
noHurry.SetDone(1, true, 10, out _);
var noHurryState = noHurry.Snapshot();
Check(noHurryState.Stage == WritingStage.Open && noHurryState.Deadline == open15 + 60 && !noHurryState.HasTrigger,
    "R15 without a hurry-up, Done changes nothing for others");

var locks = new RoundRules(hurry, count => 0);
locks.BeginNextRound(three, 0);
locks.SetDone(1, true, 10, out _);
locks.SetDone(2, true, 11, out _);
var lockState = locks.Snapshot();
Check(lockState.Participants[0].IsWritingLocked && !lockState.Participants[1].IsWritingLocked, "R15 only the hurry-up starter is locked");
Check(!locks.CanEdit(2, 12), "R15 nobody edits while Done is ticked");
Check(locks.SetDone(2, false, 12, out _) && locks.CanEdit(2, 13), "R15 a later Done player may un-tick and edit");
Check(!locks.SetDone(1, false, 13, out _) && !locks.CanEdit(1, 13), "R15 the starter stays locked");
Check(locks.Snapshot().Deadline == 25, "R15 un-ticking does not move the hurry-up deadline");
locks.SetDone(2, true, 14, out _);
locks.SetDone(3, true, 15, out _);
Check(locks.Snapshot().LockReason == WritingLockReason.AllDone, "R15 all participants Done ends writing at once");
var leaveAllDone = new RoundRules(hurry, count => 0);
leaveAllDone.BeginNextRound(three, 0);
leaveAllDone.SetDone(1, true, 10, out _);
leaveAllDone.SetDone(2, true, 11, out _);
leaveAllDone.RemoveParticipant(3, 12);
Check(leaveAllDone.Snapshot().LockReason == WritingLockReason.AllDone, "R15 the last writer leaving with everyone else Done ends writing");

var votes15 = new RoundRules(new LobbySettings { WritingSeconds = 60 }, count => 0);
votes15.BeginNextRound(three, 0);
Check(!votes15.SetEndVote(1, true, 1, out _), "R15 no end vote during the round intro");
votes15.SetEndVote(1, true, 5, out _);
votes15.SetEndVote(2, true, 5, out _);
Check(votes15.Snapshot().Stage == WritingStage.Open && votes15.Snapshot().VoteThreshold == 3, "R15 70% of 3 still needs 3 votes");
votes15.SetEndVote(3, true, 6, out _);
Check(votes15.Snapshot().LockReason == WritingLockReason.EndVote, "R15 the end vote still ends writing");

var saved = new RoundRules(hurry, count => 0);
saved.BeginNextRound(three, 0);
saved.SetDone(1, true, 10, out _);
saved.SetDone(2, true, 12, out _);
var exported = saved.ExportRecovery(14);
var restored = RoundRules.ImportRecovery(exported, hurry, count => 0, 1000);
var restoredState = restored.Snapshot();
Check(restoredState.Stage == WritingStage.HurryUp && restoredState.Deadline == 1011 && restoredState.HurryUpDeadline == 1011 &&
    restoredState.WritingDeadline == 1000 + open15 + 60 - 14 && restoredState.HurryUpStartedAt == 996,
    "R15 a checkpoint restores the hurry-up timer: " + restoredState.Deadline + "/" + restoredState.WritingDeadline);
Check(!restored.SetDone(1, false, 1001, out _) && restored.SetDone(2, false, 1001, out _),
    "R15 after restore the starter is still locked and others may un-tick");
restored.ShiftRecoveryClock(20);
Check(restored.Snapshot().Deadline == 1031 && restored.Snapshot().HurryUpDeadline == 1031, "R15 a host-wait pause shifts the hurry-up deadline");
var infiniteSaved = new RoundRules(infinite, count => 0);
infiniteSaved.BeginNextRound(three, 0);
var infiniteRestored = RoundRules.ImportRecovery(infiniteSaved.ExportRecovery(50), infinite, count => 0, 2000).Snapshot();
Check(!infiniteRestored.HasDeadline && !infiniteRestored.HasWritingDeadline && infiniteRestored.Stage == WritingStage.Open,
    "R15 a checkpoint keeps infinite writing time");
var migrated = RoundRules.ImportRecovery(saved.ExportRecovery(14), hurry, count => 0, 500);
migrated.RebindRecovery(new Dictionary<ulong, ulong> { [1] = 11, [2] = 12, [3] = 13 }, new Dictionary<ulong, ulong> { [1] = 11, [2] = 12, [3] = 13 });
Check(migrated.Snapshot().TriggerClientId == 11 && !migrated.SetDone(11, false, 501, out _), "R15 host migration keeps the starter locked under its new id");

// ---------- Request 15 group A: client-first pending actions ----------
var pending = new NamePlaceThing.Bootstrap.PendingActions();
var hostView = new LobbySnapshot { RoomLifetime = "room", Phase = MatchPhase.Ongoing,
    Players = new[] { new LobbyPlayer { ClientId = 1, DisplayName = "Ava" } },
    Round = new RoundSnapshot { Number = 2, Stage = WritingStage.Open, VoteThreshold = 1,
        Participants = new[] { new RoundParticipant { ClientId = 1 } } } };
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.WritingDone, 2, null, null, true, true, 0);
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.EndVote, 2, null, null, true, true, 0);
var pendingShown = pending.Apply(hostView, 1);
Check(pendingShown.Round.Participants[0].Done && pendingShown.Round.Participants[0].EndVote && pendingShown.Round.YesVotes == 1,
    "R15 own Done and vote show before the host confirms");
Check(!hostView.Round.Participants[0].Done && hostView.Round.YesVotes == 0, "R15 the host's snapshot itself is untouched");
Check(pending.Reconcile(hostView, 1, 1).Count == 0 && pending.Count == 2, "R15 an older snapshot keeps the actions pending");
var confirmedView = pending.Apply(hostView, 1);
var results = pending.Reconcile(confirmedView, 1, 0.12);
Check(results.Count == 2 && results.All(result => result.Confirmed && Math.Abs(result.DelaySeconds - 0.12) < 1e-9) && pending.Count == 0,
    "R15 a matching host snapshot confirms the actions and reports the delay");
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.WritingDone, 2, null, null, true, true, 10);
results = pending.Reconcile(hostView, 1, 10 + NamePlaceThing.Bootstrap.PendingActions.CONFIRM_TIMEOUT_SECONDS + 0.1);
Check(results.Count == 1 && !results[0].Confirmed && results[0].RollbackReason != null && !pending.Apply(hostView, 1).Round.Participants[0].Done,
    "R15 an unconfirmed action rolls back with a reason");
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.WritingDone, 2, null, null, true, false, 20);
Check(pending.Reconcile(hostView, 1, 40).Count == 0, "R15 a Done waiting for its saves does not time out before it is sent");
results = pending.Reject(action => action.Kind == NamePlaceThing.Bootstrap.PendingActionKind.WritingDone, "Writing is closed.");
Check(results.Count == 1 && results[0].RollbackReason == "Writing is closed." && pending.Count == 0, "R15 a host rejection rolls back and keeps its reason");
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.EndVote, 2, null, null, true, true, 0);
var nextRound = new LobbySnapshot { Phase = MatchPhase.Review, Players = hostView.Players };
results = pending.Reconcile(nextRound, 1, 1);
Check(results.Count == 1 && results[0].RollbackReason == null && pending.Count == 0, "R15 a closed round drops its pending vote quietly");
var lobbyView = new LobbySnapshot { Phase = MatchPhase.Waiting, Players = new[] { new LobbyPlayer { ClientId = 1 }, new LobbyPlayer { ClientId = 2 } } };
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.Ready, 0, null, null, true, true, 0);
var readyView = pending.Apply(lobbyView, 1);
Check(readyView.Players[0].IsReady && !readyView.Players[1].IsReady && !lobbyView.Players[0].IsReady, "R15 own Ready shows at once");
pending.Clear();
var reviewView = new LobbySnapshot { Phase = MatchPhase.Review, Review = new ReviewSnapshot { Round = 2, CategoryId = "name",
    Participants = new[] { new ReviewParticipantSnapshot { ClientId = 1 }, new ReviewParticipantSnapshot { ClientId = 2 } },
    Answers = new[] { new ReviewAnswerSnapshot { AnswerId = "a1", AuthorClientId = 2, EligibleOthers = 1, IsValid = true } } } };
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.InvalidVote, 2, "name", "a1", true, true, 0);
pending.Add(NamePlaceThing.Bootstrap.PendingActionKind.ReviewDone, 2, "name", null, true, true, 0);
var reviewShown = pending.Apply(reviewView, 1);
Check(reviewShown.Review.Answers[0].InvalidVotes == 1 && !reviewShown.Review.Answers[0].IsValid && reviewShown.Review.Participants[0].Done,
    "R15 own review vote and Review Done show at once");
results = pending.Reject(action => action.CategoryId == "name", "This review category closed.");
Check(results.Count == 2 && pending.Apply(reviewView, 1) == reviewView, "R15 a rejected review vote rolls back");

// ---------- Low 16: absent sections are null again after a JsonUtility round-trip ----------
// JsonUtility (not available outside Unity) turns a null section into a default object; build that shape directly.
var roundTripped = new LobbySnapshot { Round = new RoundSnapshot(), Review = new ReviewSnapshot() };
roundTripped.ClearEmptySections();
Check(roundTripped.Round == null && roundTripped.Review == null, "Low 16 default Round and Review become null");
var live = new LobbySnapshot { Round = new RoundSnapshot { Number = 2 }, Review = new ReviewSnapshot { Round = 2, CategoryId = "name" } };
live.ClearEmptySections();
Check(live.Round != null && live.Review != null, "Low 16 real Round and Review are kept");

// ---------- Request 16 A: answers typed while the host changes are kept and sent afterwards ----------
var offlineHandler = new Handler();
var offline = new DraftSystem(offlineHandler);
offline.Configure(3, "V", new[] { "name", "place" }, true, false);
offline.Suspend();
offline.Edit("name", "Vera", 10);
Check(offline.Present().First(draft => draft.CategoryId == "name").Text == "Vera", "R16A an answer typed during a host change is kept");
offline.Tick(20);
Check(offlineHandler.Sent.Count == 0, "R16A nothing is sent while the room is away");
offline.Configure(3, "V", new[] { "name", "place" }, true, false);
offline.Tick(30);
Check(offlineHandler.Sent.Count == 1 && offlineHandler.Sent[0].Text == "Vera", "R16A the kept answer is sent once the room is back");
var lockedOffline = new DraftSystem(new Handler());
lockedOffline.Configure(3, "V", new[] { "name" }, false, true);
lockedOffline.Suspend();
lockedOffline.Edit("name", "Vera", 10);
Check(lockedOffline.Present()[0].Text == "", "R16A a player who could not edit before the drop still cannot");
offline.Suspend();
offline.Configure(3, "V", new[] { "name", "place" }, false, true);
offline.Edit("name", "Vince", 40);
Check(offline.Present().First(draft => draft.CategoryId == "name").Text == "Vera", "R16A the room's own lock ends offline editing");

// A saved answer is sent again after a host change: the new host restores a checkpoint that may predate it.
var resendHandler = new Handler();
var resend = new DraftSystem(resendHandler);
resend.Configure(4, "V", new[] { "name" }, true, false);
resend.Edit("name", "Vera", 0);
resend.Tick(5);
resend.Acknowledge(new DraftAcknowledgement { Round = 4, CategoryId = "name", Version = resendHandler.Sent[0].Version, Committed = true });
Check(resend.Present()[0].Status == "Saved", "R16A setup: the answer is saved on the old host");
resend.Suspend();
resend.Configure(4, "V", new[] { "name" }, true, false);
resend.Tick(10);
Check(resendHandler.Sent.Count == 2 && resendHandler.Sent[1].Text == "Vera" && resendHandler.Sent[1].Version > resendHandler.Sent[0].Version,
    "R16A a saved answer is sent again to the new host");
var lockedResend = new DraftSystem(new Handler());
lockedResend.Configure(4, "V", new[] { "name" }, true, false);
lockedResend.Edit("name", "Vera", 0);
lockedResend.Suspend();
lockedResend.Configure(4, "V", new[] { "name" }, false, true);
lockedResend.Tick(10);
Check(lockedResend.Present()[0].Text == "Vera", "R16A a draft keeps its text when writing locked during the host change");
// The old host went quiet: the acknowledgement times out while the link still looks up.
var timeoutHandler = new Handler();
var timedOut = new DraftSystem(timeoutHandler);
timedOut.Configure(5, "V", new[] { "name" }, true, false);
timedOut.Edit("name", "Vince", 0);
timedOut.Tick(5);
timedOut.Tick(16);
Check(timedOut.Present()[0].CanRetry, "R16A setup: a lost acknowledgement asks for Retry");
timedOut.Suspend();
timedOut.Configure(5, "V", new[] { "name" }, true, false);
timedOut.Tick(30);
Check(!timedOut.Present()[0].CanRetry && timeoutHandler.Sent.Count == 2 && timeoutHandler.Sent[1].Text == "Vince",
    "R16A after a host change the answer is resent without a Retry tap");

// ---------- Request 16 A: the alarm only when writing time runs out ----------
NamePlaceThing.UI.TimerCue RunOut(string key)
{
    var cues = new NamePlaceThing.UI.TimerSoundCues();
    cues.Tick(key, 3, 103, 100, false);
    return cues.Tick(key, 0, 103, 103, false);
}
bool HasAlarm(NamePlaceThing.UI.TimerCue cue) => (cue & NamePlaceThing.UI.TimerCue.Alarm) != 0;
Check(HasAlarm(RunOut("writing:2")), "R16A writing time running out sounds the alarm");
Check(!HasAlarm(RunOut("review:2:name")), "R16A a review countdown running out is silent");
Check(!HasAlarm(RunOut("results:2")), "R16A the scoreboard countdown running out is silent");
var hurryCues = new NamePlaceThing.UI.TimerSoundCues();
hurryCues.Tick("writing:4", 5, 105, 100, false);
Check(HasAlarm(hurryCues.Tick("writing:4", -1, double.MaxValue, 105, true)), "R16A the hurry-up running out (host's time-up) sounds the alarm");
var switched = new NamePlaceThing.UI.TimerSoundCues();
switched.Tick("writing:5", 1, 101, 100.5, false);
Check(HasAlarm(switched.Tick("review:5:name", 30, 131, 100.6, false)), "R16A writing ending as the screen moves to review still alarms");
var reviewSwitch = new NamePlaceThing.UI.TimerSoundCues();
reviewSwitch.Tick("review:5:name", 1, 101, 100.5, false);
Check(!HasAlarm(reviewSwitch.Tick("review:5:place", 30, 131, 100.6, false)), "R16A one review category ending as the next opens is silent");
var beeps = new NamePlaceThing.UI.TimerSoundCues();
Check((beeps.Tick("review:6:name", 9, 109, 100, false) & NamePlaceThing.UI.TimerCue.Beep) != 0, "R16A review timers still beep in their last 10 s");
Check((beeps.Tick("results:6", 5, 105, 100, false) & NamePlaceThing.UI.TimerCue.Beep) != 0, "R16A the scoreboard still beeps in its last 10 s");

// ---------- Request 16 C: review score so far and past rounds come from the same scored results ----------
var r16Answers = new Dictionary<string, Dictionary<string, string[]>>
{
    ["ava"] = new() { ["name"] = new[] { "Rosa", "Ranna" } },
    ["ben"] = new() { ["name"] = new[] { "Rosa" } },
    ["cid"] = new() { ["name"] = new[] { "Rex" } },
};
var r16Clients = new Dictionary<ulong, string> { [1] = "ava", [2] = "ben", [3] = "cid" };
var r16Review = new ReviewSystem(2, new[] { "name" }, r16Answers, r16Clients, r16Clients);
r16Review.OpenNext(0, 60);
var r16Shown = r16Review.Snapshot();
var ranna = r16Shown.Answers.First(answer => answer.Text == "Ranna");
r16Review.SetVote(2, 2, "name", ranna.AnswerId, true, 1, out _);
r16Review.SetVote(3, 2, "name", ranna.AnswerId, true, 1, out _);
var r16Seen = r16Review.Snapshot();
foreach (ulong voter in new ulong[] { 1, 2, 3 }) r16Review.SetDone(voter, 2, "name", true, 2, out _);
var r16Locked = r16Review.Lock(2);
var lockedRanna = r16Locked.Answers.First(answer => answer.Text == "Ranna");
Check(lockedRanna.InvalidVotes == 2 && lockedRanna.EligibleOthers == 2 && !lockedRanna.IsValid,
    "R16C the locked category keeps each answer's votes as the review showed them");
Check(r16Locked.Answers.Length == r16Seen.Answers.Length &&
      r16Locked.Answers.All(locked => r16Seen.Answers.Any(seen => seen.AnswerId == locked.AnswerId && seen.Text == locked.Text &&
          seen.IsValid == locked.IsValid && seen.InvalidVotes == locked.InvalidVotes && seen.EligibleOthers == locked.EligibleOthers)),
    "R16C every answer review showed is in the locked result with the same mark and votes");
var r16Restored = NamePlaceThing.Recovery.RecoveryJson.Read<LockedCategoryResult>(NamePlaceThing.Recovery.RecoveryJson.Capture(new { Locked = r16Locked }), "Locked");
Check(r16Restored.Answers.First(answer => answer.Text == "Ranna").InvalidVotes == 2,
    "R16C votes survive a host hand-over checkpoint of the locked result");
var r16Score = new ScoringSystem().ScoreLockedCategory(r16Locked, r16Clients.Values);
var r16Keys = new Dictionary<string, string> { ["ava"] = "key-a", ["ben"] = "key-b", ["cid"] = "key-c" };
var r16Profiles = new Dictionary<string, PlayerProfile>
{
    ["ava"] = new PlayerProfile { Name = "Ava", Face = ":)", Color = 1 }, ["ben"] = new PlayerProfile { Name = "Ben", Face = ":D", Color = 2 }, ["cid"] = new PlayerProfile { Name = "Cid", Face = ":P", Color = 3 },
};
var r16Completed = CategoryScoreSnapshot.Create(r16Score, r16Locked, r16Keys, r16Profiles);
Check(r16Completed.Decisions.Length == 4 && r16Completed.Decisions.Count(decision => decision.PlayerKey == "key-a") == 2,
    "R16C the published category (what Past rounds shows) lists every reviewed answer, rejected ones included");
Check(r16Completed.Decisions.First(decision => decision.Text == "Ranna").InvalidVotes == 2 &&
      r16Completed.Decisions.First(decision => decision.Text == "Ranna").EligibleOthers == 2,
    "R16C the published category carries the votes to Past rounds");
var r16Ava = r16Completed.Awards.First(award => award.PlayerKey == "key-a");
Check(r16Ava.SelectedAnswer == "Rosa" && r16Ava.Points == 5 && r16Completed.Awards.First(award => award.PlayerKey == "key-c").Points == 10,
    "R16C points: shared Rosa 5 each, unique Rex 10, rejected Ranna none");
var r16History = new NamePlaceThing.History.HistoryRound
{
    Summary = new NamePlaceThing.History.HistoryRoundSummary { Round = 2, Letter = "R", PublishedRevision = 9 },
    Categories = new[] { new NamePlaceThing.History.HistoryCategory { Label = "Name", Result = r16Completed } },
    Standings = new[]
    {
        new ScoreRowSnapshot { PlayerKey = "key-c", DisplayName = "Cid", TotalPoints = 30, RoundPoints = 10, Rank = 1 },
        new ScoreRowSnapshot { PlayerKey = "key-a", DisplayName = "Ava", TotalPoints = 20, RoundPoints = 5, Rank = 2 },
    },
};
var r16Players = NamePlaceThing.History.HistoryPlayers.Order(r16History);
Check(r16Players.Select(player => player.PlayerKey).SequenceEqual(new[] { "key-c", "key-a", "key-b" }) && r16Players[2].DisplayName == "Ben",
    "R16C Past rounds player chips: leaderboard order, then players only seen in a category");
var r16Lobby = new LobbySnapshot
{
    CurrentRound = 2, StandingsRound = 1,
    Standings = new[]
    {
        new ScoreRowSnapshot { PlayerKey = "key-c", DisplayName = "Cid", TotalPoints = 20, Rank = 1 },
        new ScoreRowSnapshot { PlayerKey = "key-a", DisplayName = "Ava", TotalPoints = 15, Rank = 2 },
        new ScoreRowSnapshot { PlayerKey = "key-b", DisplayName = "Ben", TotalPoints = 15, Rank = 2 },
    },
    CompletedCategories = new[] { r16Completed },
    Players = new[]
    {
        new LobbyPlayer { ClientId = 1, PlayerKey = "key-a", DisplayName = "Ava" },
        new LobbyPlayer { ClientId = 2, PlayerKey = "key-b", DisplayName = "Ben" },
        new LobbyPlayer { ClientId = 3, PlayerKey = "key-c", DisplayName = "Cid" },
        new LobbyPlayer { ClientId = 4, PlayerKey = "key-d", DisplayName = "Dee" },
    },
};
var running = RunningScores.Build(r16Lobby);
Check(running.Select(row => row.PlayerKey + ":" + row.TotalPoints + ":+" + row.RoundPoints + ":#" + row.Rank).SequenceEqual(
        new[] { "key-c:30:+10:#1", "key-a:20:+5:#2", "key-b:20:+5:#2", "key-d:0:+0:#4" }),
    "R16C review score so far: earlier total + this round's scored categories, ranked with ties: " +
    string.Join(" ", running.Select(row => row.PlayerKey + ":" + row.TotalPoints + ":+" + row.RoundPoints + ":#" + row.Rank)));
r16Lobby.StandingsRound = 2;
r16Lobby.CompletedCategories = Array.Empty<CategoryScoreSnapshot>();
r16Lobby.Standings = r16History.Standings;
var published = RunningScores.Build(r16Lobby);
Check(published[0].PlayerKey == "key-c" && published[0].TotalPoints == 30 && published[0].RoundPoints == 10,
    "R16C once the round is published the score so far is the new standings (no double count)");

Console.WriteLine();
Console.WriteLine(passed + " passed, " + failed.Count + " failed.");
return failed.Count == 0 ? 0 : 1;

namespace NamePlaceThing.UI
{
    // Stand-in for the Unity component; TimerSoundCues only reads this constant.
    static class TimerView { public const int URGENT_SECONDS = 10; }
}

sealed class Handler : IAnswersHandler
{
    public readonly List<DraftChunk> Sent = new();
    public bool Done;
    public void SendDraftChunk(DraftChunk chunk) { Sent.Add(chunk); }
    public void SendAcknowledgedDone() { Done = true; }
    public void OnDraftsChanged() { }
}
