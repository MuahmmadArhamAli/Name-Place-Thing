using System;
using System.Collections.Generic;
using System.Linq;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;

static class RoundAndScoringChecks
{
    public static IEnumerable<(string Name, Func<string> Run)> All()
    {
        yield return ("H6 all participants leave while waiting for Done", AllLeaveWhileWaiting);
        yield return ("H6 empty round reaches the normal deadline", EmptyAtNormalDeadline);
        yield return ("H6 recovery rebinding keeps nobody", RebindKeepsNobody);
        yield return ("H6 imported empty waiting round locks on first advance", ImportedEmptyRound);
        yield return ("H6 one remaining participant keeps waiting and Done starts tick-tick", OneRemaining);
        yield return ("H7 scoring alone commits no points", ScoreDoesNotCommit);
        yield return ("H7 commit adds points exactly once", CommitOnce);
        yield return ("H7 scoring after commit returns the committed result", ScoreAfterCommit);
    }

    #region Round rules
    private const double NORMAL_DEADLINE = RoundRules.ROUND_INTRO_SECONDS + 60;

    private static RoundRules TickTickRound()
    {
        var rules = new RoundRules(new LobbySettings { TickTickEnabled = true }, count => 0);
        rules.BeginNextRound(new Dictionary<ulong, string> { [1] = "a", [2] = "b" }, 0);
        return rules;
    }

    private static string Expect(RoundRules rules, WritingStage stage, WritingLockReason reason)
    {
        var state = rules.Snapshot();
        return state.Stage == stage && state.LockReason == reason ? null : $"was {state.Stage}/{state.LockReason}";
    }

    private static string AllLeaveWhileWaiting()
    {
        var rules = TickTickRound();
        rules.Advance(NORMAL_DEADLINE + 1);
        var waiting = Expect(rules, WritingStage.WaitingForDone, WritingLockReason.None);
        if (waiting != null) return waiting;
        rules.RemoveParticipant(1, NORMAL_DEADLINE + 2);
        rules.RemoveParticipant(2, NORMAL_DEADLINE + 3);
        return Expect(rules, WritingStage.Locked, WritingLockReason.NoParticipants);
    }

    private static string EmptyAtNormalDeadline()
    {
        var rules = TickTickRound();
        rules.RemoveParticipant(1, 1);
        rules.RemoveParticipant(2, 2);
        var early = Expect(rules, WritingStage.Protected, WritingLockReason.None);
        if (early != null) return early;
        if (!rules.Advance(NORMAL_DEADLINE + 1)) return "Advance did not report the lock";
        return Expect(rules, WritingStage.Locked, WritingLockReason.NoParticipants);
    }

    private static string RebindKeepsNobody()
    {
        var rules = TickTickRound();
        rules.Advance(NORMAL_DEADLINE + 1);
        rules.RebindRecovery(new Dictionary<ulong, ulong>());
        return Expect(rules, WritingStage.Locked, WritingLockReason.NoParticipants);
    }

    private static string ImportedEmptyRound()
    {
        var rules = TickTickRound();
        rules.Advance(NORMAL_DEADLINE + 1);
        var state = rules.ExportRecovery(NORMAL_DEADLINE + 2);
        // A live round now locks when it empties, so empty the checkpoint itself.
        state["State"]["Participants"] = new Newtonsoft.Json.Linq.JArray();
        state["Identities"] = new Newtonsoft.Json.Linq.JObject();
        var imported = RoundRules.ImportRecovery(state, new LobbySettings { TickTickEnabled = true }, count => 0, 500);
        var waiting = Expect(imported, WritingStage.WaitingForDone, WritingLockReason.None);
        if (waiting != null) return waiting;
        if (!imported.Advance(500)) return "first Advance did not report the lock";
        if (imported.Advance(501)) return "second Advance reported another change";
        return Expect(imported, WritingStage.Locked, WritingLockReason.NoParticipants);
    }

    private static string OneRemaining()
    {
        var rules = TickTickRound();
        rules.Advance(NORMAL_DEADLINE + 1);
        rules.RemoveParticipant(2, NORMAL_DEADLINE + 2);
        if (rules.Advance(NORMAL_DEADLINE + 3)) return "Advance reported a change";
        var waiting = Expect(rules, WritingStage.WaitingForDone, WritingLockReason.None);
        if (waiting != null) return waiting;
        if (!rules.SetDone(1, true, NORMAL_DEADLINE + 4, out var error)) return error;
        return Expect(rules, WritingStage.TickTick, WritingLockReason.None);
    }
    #endregion

    #region Scoring
    private static readonly string[] IDENTITIES = { "a", "b" };

    private static LockedCategoryResult Locked() => new(1, "name", new[]
    {
        new LockedReviewAnswer("1", "a", "Apple", true),
        new LockedReviewAnswer("2", "b", "Banana", true)
    });

    private static int Total(ScoringSystem scoring) => scoring.GetStandings(1).Sum(row => row.TotalPoints);

    private static string ScoreDoesNotCommit()
    {
        var scoring = new ScoringSystem();
        var score = scoring.ScoreLockedCategory(Locked(), IDENTITIES);
        if (score.Awards.Sum(award => award.Points) != 20) return "unexpected awards";
        if (scoring.GetStandings(1).Length != 0) return "standings changed";
        return scoring.IsCategoryCommitted(1, "name") ? "reported committed" : null;
    }

    private static string CommitOnce()
    {
        var scoring = new ScoringSystem();
        var score = scoring.ScoreLockedCategory(Locked(), IDENTITIES);
        if (!scoring.CommitCategory(score)) return "first commit refused";
        if (!scoring.IsCategoryCommitted(1, "name")) return "not reported committed";
        if (scoring.IsCategoryCommitted(2, "name") || scoring.IsCategoryCommitted(1, "place")) return "wrong category key";
        if (scoring.CommitCategory(score)) return "second commit accepted";
        if (Total(scoring) != 20) return "total was " + Total(scoring);
        return scoring.GetStandings(1).All(row => row.RoundPoints == 10) ? null : "round points wrong";
    }

    private static string ScoreAfterCommit()
    {
        var scoring = new ScoringSystem();
        var score = scoring.ScoreLockedCategory(Locked(), IDENTITIES);
        scoring.CommitCategory(score);
        if (!ReferenceEquals(score, scoring.ScoreLockedCategory(Locked(), IDENTITIES))) return "recomputed";
        return Total(scoring) == 20 ? null : "total changed";
    }
    #endregion
}
