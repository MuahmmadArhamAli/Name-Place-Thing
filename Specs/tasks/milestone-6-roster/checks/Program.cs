using NamePlaceThing.Answers;
using NamePlaceThing.Match;
using NamePlaceThing.Review;

var count = 0;
void Check(bool value, string label) { count++; if (!value) throw new Exception(label); }
var identities = new Dictionary<ulong, string> { [0] = "host", [1] = "one", [2] = "two", [3] = "three" };
RoundRules Round(bool editAfterDone = false) {
    var rules = new RoundRules(new LobbySettings { Rounds = 2, WritingSeconds = 10, TickTickEnabled = true,
        TickTickSeconds = 100, EditAfterDone = editAfterDone }, _ => 0);
    rules.BeginNextRound(identities, 0);
    return rules;
}
var writing = Round();
writing.SetDone(1, true, 1, out _);
Check(writing.HasWritingLock(1), "permanent Done lock before departure");
writing.RemoveParticipant(1, 2);
writing.RemoveParticipant(1, 2);
Check(writing.Snapshot().Participants.Length == 3, "idempotent live removal");
Check(writing.RestoreParticipant(1, 1, 10, "one", true, 3), "same Writing return");
Check(!writing.CanEdit(10, 3) && !writing.SetDone(10, false, 3, out _), "return cannot bypass permanent Done lock");
Check(!writing.Snapshot().Participants.Single(p => p.ClientId == 10).Done, "removed live Done stays cleared");
Check(!writing.RestoreParticipant(1, 1, 11, "one", false, 3), "duplicate stable identity rejected");
var reversible = Round(true);
reversible.SetDone(1, true, 1, out _);
Check(!reversible.HasWritingLock(1), "reversible Done remains reversible");
reversible.RemoveParticipant(1, 2);
Check(reversible.RestoreParticipant(1, 1, 10, "one", false, 3) && reversible.CanEdit(10, 3), "reversible return edits with cleared Done");
var votes = Round();
votes.Advance(10);
votes.SetEndVote(0, true, 11, out _);
votes.SetEndVote(1, true, 11, out _);
Check(votes.Snapshot().VoteThreshold == 3, "70 percent before departure");
votes.RemoveParticipant(3, 12);
Check(votes.Snapshot().Stage != WritingStage.Locked && votes.Snapshot().VoteThreshold == 3, "three-player ceiling");
votes.RemoveParticipant(2, 12);
Check(votes.Snapshot().Stage == WritingStage.Locked, "departure immediately reevaluates end threshold");
Check(!votes.RestoreParticipant(1, 2, 12, "two", false, 12), "closed Writing cannot reopen");
var answers = new AnswerSystem(1, "A", new[] { "name" });
DraftChunk Chunk(long version, string text, bool final = true, int offset = 0) => new() { Round = 1,
    CategoryId = "name", Version = version, Text = text, Final = final, Offset = offset };
Check(answers.Receive("one", Chunk(1, "Apple"), true, 0).Committed, "accepted answer");
answers.Receive("one", Chunk(2, "Apr", false), true, 1);
answers.ClearPendingDrafts("one");
Check(answers.Receive("one", Chunk(2, "icot", true, 3), true, 2).Error != null, "departure drops partial upload");
Check(answers.Receive("one", Chunk(1, "Apple"), true, 3).Error != null, "departure retains committed version");
answers.Lock();
Check(answers.CopyLockedAnswers()["one"]["name"].Single() == "Apple", "departure retains accepted attribution");
var reviewAnswers = new Dictionary<string, Dictionary<string, string[]>> {
    ["one"] = new() { ["name"] = new[] { "Apple" }, ["place"] = new[] { "Athens" } } };
var review = new ReviewSystem(1, new[] { "name", "place" }, reviewAnswers, identities, identities);
review.OpenNext(0, 100);
var id = review.Snapshot().Answers.Single().AnswerId;
review.SetVote(2, 1, "name", id, true, 1, out _);
Check(review.Snapshot().Answers.Single().IsValid, "one of three below invalid threshold");
review.SetDone(2, 1, "name", true, 1, out _);
review.RemoveParticipant(3);
Check(!review.Snapshot().Answers.Single().IsValid, "departure recalculates invalid threshold");
review.RemoveParticipant(2);
Check(review.Snapshot().Answers.Single().InvalidVotes == 0 && review.Snapshot().Answers.Single().IsValid,
    "departed reviewer vote removed");
Check(review.RestoreParticipant(1, "name", 20, "two", 2), "same category return");
Check(!review.Snapshot().Participants.Single(p => p.ClientId == 20).Done &&
    review.Snapshot().Answers.Single().InvalidVotes == 0, "live Review flags stay cleared");
review.RemoveParticipant(1);
Check(review.Snapshot().Answers.Single().Text == "Apple", "departed author answer retained");
review.SetDone(0, 1, "name", true, 3, out _);
review.SetDone(20, 1, "name", true, 3, out _);
Check(review.ShouldLock(3) && review.Lock(3).Answers.Length == 1, "remaining Done locks with retained answer");
review.OpenNext(4, 100);
Check(!review.RestoreParticipant(1, "name", 10, "one", 5), "return cannot reopen old review category");
var handler = new DraftHandler();
var localDrafts = new DraftSystem(handler);
localDrafts.Configure(1, "A", new[] { "name" }, true, false);
localDrafts.Edit("name", "Apple", 0);
localDrafts.RequestDone();
localDrafts.Tick(1);
var originalVersion = handler.Sent.Single().Version;
localDrafts.Suspend();
localDrafts.Acknowledge(new DraftAcknowledgement { Round = 1, CategoryId = "name", Version = originalVersion, Committed = true });
localDrafts.Configure(1, "A", new[] { "name" }, true, false);
localDrafts.Tick(2);
Check(handler.Sent.Count == 2 && handler.Sent[1].Version > originalVersion && handler.Sent[1].Offset == 0,
    "uncertain draft resumes with fresh version from offset zero");
Check(localDrafts.Present().Single().Text == "Apple" && !handler.Done, "local text retained and pending Done cleared");
Console.WriteLine($"Passed {count} roster assertions.");

class DraftHandler : IAnswersHandler
{
    public readonly List<DraftChunk> Sent = new();
    public bool Done;
    public void SendDraftChunk(DraftChunk chunk) => Sent.Add(chunk);
    public void SendAcknowledgedDone() => Done = true;
    public void OnDraftsChanged() { }
}
