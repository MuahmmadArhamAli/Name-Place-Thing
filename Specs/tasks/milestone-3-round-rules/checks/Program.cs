using NamePlaceThing.Match;

static class Program
{
    private static int _assertions;
    static void Check(bool condition, string message)
    {
        _assertions++;
        if (!condition) throw new Exception(message);
    }
    static Dictionary<ulong, string> Players(int count = 3)
    {
        var players = new Dictionary<ulong, string>();
        for (ulong id = 1; id <= (ulong)count; id++) players.Add(id, "identity-" + id);
        return players;
    }
    static RoundRules Rules(bool tick = true, bool edit = true, int rounds = 26)
    {
        return new RoundRules(new LobbySettings { Rounds = rounds, WritingSeconds = 10,
            TickTickEnabled = tick, TickTickSeconds = 5, EditAfterDone = edit }, count => count - 1);
    }
    static void Main()
    {
        var basic = Rules(false);
        Check(basic.BeginNextRound(Players(), 100), "begin basic");
        Check(!basic.BeginNextRound(Players(), 101), "cannot cycle open writing");
        Check(basic.SetDone(1, true, 101, out _), "basic Done");
        Check(basic.Snapshot().Stage == WritingStage.Protected, "Done does not lock basic");
        Check(!basic.CanEdit(1, 102) && basic.CanEdit(2, 102), "Done edit gate");
        Check(!basic.SetDone(2, true, 110, out _), "deadline rejects RPC before Update");
        Check(basic.Snapshot().LockReason == WritingLockReason.NormalDeadline, "basic expiry");
        Check(!basic.Advance(120), "idempotent lock");
        Check(!basic.SetEndVote(1, true, 120, out _), "locked vote rejected");

        var letters = Rules(false);
        var used = new HashSet<string>();
        for (var round = 1; round <= 26; round++)
        {
            Check(letters.BeginNextRound(Players(), round * 20), "next round");
            Check(used.Add(letters.Snapshot().Letter), "unique letter");
            letters.Advance(round * 20 + 10);
        }
        Check(!letters.BeginNextRound(Players(), 1000), "letter exhaustion");
        var limited = Rules(false, true, 1);
        limited.BeginNextRound(Players(), 0); limited.Advance(10);
        Check(!limited.BeginNextRound(Players(), 11), "configured round limit");

        var tick = Rules();
        tick.BeginNextRound(Players(), 0);
        Check(!tick.SetEndVote(1, true, 9, out _), "protected vote rejected");
        tick.SetDone(2, true, 1, out _); tick.SetDone(1, true, 1, out _);
        Check(tick.Snapshot().Stage == WritingStage.Protected, "protected countdown");
        tick.Advance(10);
        Check(tick.Snapshot().TriggerClientId == 1 && tick.Snapshot().Deadline == 15, "identity tie break");
        Check(!tick.SetDone(1, false, 11, out _), "trigger cannot unmark");
        Check(tick.SetDone(2, false, 11, out _), "other Done may unmark");
        Check(tick.Snapshot().Deadline == 15, "countdown survives unmark");
        Check(!tick.CanEdit(3, 15), "tick expiry edit rejected");
        Check(tick.Snapshot().LockReason == WritingLockReason.TickTickDeadline, "tick expiry");

        var waiting = Rules(); waiting.BeginNextRound(Players(), 0); waiting.Advance(20);
        Check(waiting.Snapshot().Stage == WritingStage.WaitingForDone && !waiting.Snapshot().HasDeadline, "indefinite wait");
        Check(waiting.CanEdit(1, 100000), "indefinite editable");
        Check(!waiting.SetDone(4, true, 100000, out _), "late join Done denied");
        Check(!waiting.SetEndVote(4, true, 100000, out _), "late join vote denied");
        waiting.SetDone(3, true, 100000, out _);
        Check(waiting.Snapshot().Deadline == 100005 && waiting.Snapshot().TriggerClientId == 3, "later Done trigger");

        var permanent = Rules(true, false); permanent.BeginNextRound(Players(), 0);
        permanent.SetDone(1, true, 1, out _);
        Check(!permanent.SetDone(1, false, 2, out _), "permanent Done");
        var editable = Rules(); editable.BeginNextRound(Players(), 0);
        editable.SetDone(1, true, 1, out _); editable.SetDone(1, false, 2, out _);
        editable.SetDone(2, true, 3, out _); editable.Advance(10);
        Check(editable.Snapshot().TriggerClientId == 2, "unmarked Done excluded");
        var delayed = Rules(); delayed.BeginNextRound(Players(), 0); delayed.SetDone(1, true, 2, out _); delayed.Advance(20);
        Check(delayed.Snapshot().Stage == WritingStage.Locked, "delayed frame respects absolute deadlines");

        foreach (var count in new[] { 2, 3, 20 })
        {
            var vote = Rules(); vote.BeginNextRound(Players(count), 0); vote.Advance(10);
            var threshold = RoundRules.Threshold(count);
            Check(threshold == (count == 2 ? 2 : count == 3 ? 3 : 14), "70 percent threshold");
            vote.SetEndVote(1, true, 11, out _); vote.SetEndVote(1, false, 11, out _);
            Check(vote.Snapshot().YesVotes == 0, "vote retraction");
            for (ulong id = 1; id < (ulong)threshold; id++) vote.SetEndVote(id, true, 11, out _);
            Check(vote.Snapshot().Stage != WritingStage.Locked, "abstentions in denominator");
            vote.SetEndVote((ulong)threshold, true, 11, out _);
            Check(vote.Snapshot().LockReason == WritingLockReason.EndVote, "threshold locks immediately");
        }
        var departure = Rules(); departure.BeginNextRound(Players(), 0); departure.Advance(10);
        departure.SetEndVote(1, true, 11, out _); departure.SetEndVote(2, true, 11, out _);
        departure.RemoveParticipant(3, 11);
        Check(departure.Snapshot().LockReason == WritingLockReason.EndVote, "departure recomputes denominator");
        var removal = Rules(); removal.BeginNextRound(Players(), 0);
        removal.SetDone(1, true, 1, out _); removal.RemoveParticipant(1, 2); removal.Advance(10);
        Check(removal.Snapshot().Stage == WritingStage.WaitingForDone, "departure removes Done");
        var copy = removal.Snapshot(); copy.Participants[0].Done = true;
        Check(!removal.Snapshot().Participants[0].Done, "public snapshots do not mutate authority");
        // A pending kick leaves the rules participant untouched until removal is confirmed.
        // MatchSystem's pending-sender gate is inspected separately; this checks its rule-state boundary.
        var pendingKick = Rules(); pendingKick.BeginNextRound(Players(), 0);
        pendingKick.SetDone(3, true, 1, out _); pendingKick.Advance(10);
        pendingKick.SetEndVote(1, true, 11, out _); pendingKick.SetEndVote(2, true, 11, out _);
        var pendingState = pendingKick.Snapshot();
        Check(pendingState.Participants.Length == 3 && pendingState.VoteThreshold == 3, "pending kick retains denominator");
        Check(pendingState.YesVotes == 2 && pendingState.Stage == WritingStage.TickTick, "pending kick cannot cause early vote lock");
        Check(pendingState.Participants.Single(player => player.ClientId == 3).Done, "pending kick retains Done");
        // Failed removal sends no removal command, so the prior state and eligibility survive.
        pendingKick.Advance(12);
        Check(pendingKick.Snapshot().Participants.Length == 3 && pendingKick.Snapshot().VoteThreshold == 3,
            "failed kick preserves denominator");
        Check(pendingKick.SetEndVote(3, true, 12, out _), "failed kick participant can vote after pending gate clears");
        Check(pendingKick.Snapshot().LockReason == WritingLockReason.EndVote, "failed kick needs third vote");
        var successfulKick = Rules(); successfulKick.BeginNextRound(Players(), 0); successfulKick.Advance(10);
        successfulKick.SetEndVote(1, true, 11, out _); successfulKick.SetEndVote(2, true, 11, out _);
        successfulKick.RemoveParticipant(3, 12);
        Check(successfulKick.Snapshot().Participants.Length == 2 && successfulKick.Snapshot().VoteThreshold == 2,
            "successful kick reduces denominator");
        Check(successfulKick.Snapshot().LockReason == WritingLockReason.EndVote, "successful kick evaluates near-threshold votes");
        successfulKick.RemoveParticipant(3, 12);
        Check(successfulKick.Snapshot().Participants.Length == 2 && successfulKick.Snapshot().LockReason == WritingLockReason.EndVote,
            "duplicate departure cannot alter locked result");
        Console.WriteLine($"PASS: {_assertions} deterministic assertions");
    }
}
