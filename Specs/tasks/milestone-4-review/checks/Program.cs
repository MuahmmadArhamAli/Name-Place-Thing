using NamePlaceThing.Review;

var answers = new Dictionary<string, Dictionary<string, string[]>>
{
    ["a"] = new() { ["name"] = new[] { "Alice", "alice", " Aaron " }, ["place"] = new[] { "Athens" } },
    ["b"] = new() { ["name"] = new[] { "Ava" } }
};
var eligible = new Dictionary<ulong, string> { [1] = "a", [2] = "b", [3] = "c" };
var review = new ReviewSystem(1, new[] { "name", "place", "thing" }, answers, eligible, eligible);
void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
Check(review.OpenNext(0, 10), "first category opens");
var first = review.Snapshot();
Check(first.Answers.Length == 3 && first.Answers.All(a => a.Text != "Athens"), "dedupe and isolation");
var alice = first.Answers.Single(a => a.Text == "Alice");
Check(typeof(ReviewAnswerSnapshot).GetField("AuthorIdentity") == null, "public snapshot has no service identity field");
Check(!alice.AnswerId.Contains("a:") && alice.AuthorClientId == 1 && alice.AuthorDisplayName == "Player 1", "public author metadata");
Check(!review.SetVote(1, 1, "name", alice.AnswerId, true, 1, out _), "own answer rejected");
Check(review.SetVote(2, 1, "name", alice.AnswerId, true, 1, out _), "first vote");
Check(!review.Snapshot().Answers.Single(a => a.AnswerId == alice.AnswerId).IsValid, "half of two rejects");
Check(review.SetVote(2, 1, "name", alice.AnswerId, false, 2, out _), "retract vote");
Check(review.Snapshot().Answers.Single(a => a.AnswerId == alice.AnswerId).IsValid, "retraction restores validity");
Check(review.SetDone(1, 1, "name", true, 2, out _), "done");
Check(review.SetDone(1, 1, "name", false, 2, out _), "undo done");
review.RemoveParticipant(3);
Check(review.SetVote(2, 1, "name", alice.AnswerId, true, 3, out _), "vote after departure");
Check(!review.Snapshot().Answers.Single(a => a.AnswerId == alice.AnswerId).IsValid, "one of one rejects");
Check(!review.SetVote(2, 1, "place", alice.AnswerId, true, 3, out _), "stale category");
var locked = review.Lock(10);
Check(locked != null && locked.Answers.Length == 3, "deadline locks");
Check(locked.Answers.Single(a => a.Text == "Alice").AuthorIdentity == "a", "private scoring identity retained");
Check(review.Lock(10) == null, "idempotent lock");
Check(review.OpenNext(10, 10), "second category opens");
Check(review.Snapshot().Answers.Single().Text == "Athens", "second reveal");
Check(review.Lock(20) != null && review.OpenNext(20, 10), "empty category opens");
Check(review.Snapshot().Answers.Length == 0, "empty category visible");
Check(review.Lock(30) != null && !review.OpenNext(30, 10) && review.IsComplete, "final category closes");
var many = new Dictionary<ulong, string>();
for (ulong id = 1; id <= 20; id++) many[id] = "p" + id;
var crowded = new ReviewSystem(2, new[] { "name" }, new() { ["p1"] = new() { ["name"] = new[] { "Alice" } } }, many, many);
crowded.OpenNext(0, 5);
var answerId = crowded.Snapshot().Answers.Single().AnswerId;
for (ulong id = 2; id <= 10; id++) Check(crowded.SetVote(id, 2, "name", answerId, true, 1, out _), "20-player vote");
Check(crowded.Snapshot().Answers.Single().IsValid, "nine of nineteen does not reject");
crowded.SetVote(11, 2, "name", answerId, true, 1, out _);
Check(!crowded.Snapshot().Answers.Single().IsValid, "ten of nineteen rejects");
crowded.RemoveParticipant(11);
Check(!crowded.Snapshot().Answers.Single().IsValid, "nine of eighteen rejects after departure");
var solo = new ReviewSystem(3, new[] { "name" }, new() { ["p1"] = new() { ["name"] = new[] { "Alice" } } },
    new() { [1] = "p1" }, new() { [1] = "p1" });
solo.OpenNext(0, 5);
Check(solo.Snapshot().Answers.Single().IsValid, "zero eligible others valid");
Check(solo.SetDone(1, 3, "name", true, 1, out _) && solo.ShouldLock(1), "all done early lock");
Console.WriteLine("Review checks passed.");
