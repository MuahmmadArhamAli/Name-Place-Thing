using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;

static class Program
{
    static int checks;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static LockedCategoryResult Input(int round, string category, params (string player, string text, bool valid)[] lines)
    {
        return new LockedCategoryResult(round, category, lines.Select((x, i) => new LockedReviewAnswer(i.ToString(), x.player, x.text, x.valid)).ToArray());
    }
    static int Score(CategoryScoreResult result) => result.Awards.Sum(x => x.Points);
    static int Oracle(string[][] choices, int player, string[] selected)
    {
        if (player == choices.Length)
        {
            int sum = 0;
            foreach (string word in selected) if (word != null) sum += selected.Count(x => x == word) == 1 ? 10 : 5;
            return sum;
        }
        if (choices[player].Length == 0) { selected[player] = null; return Oracle(choices, player + 1, selected); }
        int best = 0;
        foreach (string word in choices[player]) { selected[player] = word; best = Math.Max(best, Oracle(choices, player + 1, selected)); }
        return best;
    }
    static CategoryScoreResult Award(ScoringSystem scoring, LockedCategoryResult locked, IEnumerable<string> identities)
    {
        var result = scoring.ScoreLockedCategory(locked, identities);
        scoring.CommitCategory(result);
        return result;
    }
    static void Main()
    {
        var scoring = new ScoringSystem();
        var first = Input(1, "c", ("a", " Apple ", true), ("a", "apple", true), ("a", "Apple  Pie", false), ("b", "APPLE", true));
        var award = Award(scoring, first, new[] { "b", "a" });
        Check(Score(award) == 10, "shared case/trim");
        Check(award.Awards[0].SelectedAnswer == "APPLE", "canonical deterministic");
        Check(ReferenceEquals(award, Award(scoring, first, new[] { "a", "b" })), "exactly once");
        Check(scoring.GetStandings(1).Sum(x => x.TotalPoints) == 10, "no duplicate points");
        var second = Input(2, "c", ("a", "Apple Pie", true), ("b", "Apple  Pie", true), ("late", "Apple Pie", true));
        var next = Award(scoring, second, new[] { "a", "b" });
        Check(Score(next) == 20, "internal spaces and late exclusion");
        Check(scoring.GetStandings(2).Sum(x => x.TotalPoints) == 30, "cumulative");
        Check(scoring.GetStandings(2).All(x => x.RoundPoints == 10), "round points");
        var departed = Award(new ScoringSystem(), Input(1, "c", ("away", "A", true), ("home", "A", true)), new[] { "away", "home" });
        Check(Score(departed) == 10, "departed retained");
        var tie = Input(1, "c", ("b", "B", true), ("a", "B", true), ("a", "A", true), ("b", "A", true));
        var tied = Award(new ScoringSystem(), tie, new[] { "b", "a" });
        Check(tied.Awards[0].SelectedAnswer == "A" && tied.Awards[1].SelectedAnswer == "B", "lex tie");
        Check(tied.Awards.All(x => x.Points == 10), "tie scores");
        Check(Award(new ScoringSystem(), Input(1, "c", ("a", "A", true), ("b", "A", true), ("b", "B", true), ("a", "B", true)), new[] { "a", "b" }).Awards[0].SelectedAnswer == "A", "arrival independence");
        var tiedRows = new ScoringSystem();
        Award(tiedRows, Input(1, "c", ("b", "B", true), ("a", "A", true)), new[] { "b", "a" });
        Check(tiedRows.GetStandings(1)[0].Identity == "a" && tiedRows.GetStandings(1)[1].Rank == 1, "standings tie order and equal rank");
        var reviewLock = new LockedCategoryResult(1, "name", new [] {
            new LockedReviewAnswer("answer-1", "secret-a", "Alice", true),
            new LockedReviewAnswer("answer-2", "secret-a", "Amy", true),
            new LockedReviewAnswer("answer-3", "secret-b", "Alex", false) });
        var reviewScore = Award(new ScoringSystem(), reviewLock, new[] { "secret-a", "secret-b" });
        var keys = new Dictionary<string, string> { ["secret-a"] = "scorer-1", ["secret-b"] = "scorer-2" };
        var labels = new Dictionary<string, string> { ["secret-a"] = "Player 1", ["secret-b"] = "Player 2" };
        var published = CategoryScoreSnapshot.Create(reviewScore, reviewLock, keys, labels);
        var futureLock = Input(1, "future-category", ("secret-a", "FutureSecretAnswer", true));
        Check(futureLock.Answers.Length == 1, "future category fixture");
        Check(published.Decisions.Length == 3, "all locked answers retained");
        Check(published.Decisions.Any(x => x.Text == "Alex" && !x.IsValid), "rejected decision retained");
        Check(published.Decisions.Count(x => x.IsValid) == 2 && published.Awards.Count(x => x.Points > 0) == 1,
            "unselected valid decision retained");
        var publicJson = System.Text.Json.JsonSerializer.Serialize(published, new System.Text.Json.JsonSerializerOptions { IncludeFields = true });
        Check(!publicJson.Contains("secret-a") && !publicJson.Contains("secret-b") &&
            !publicJson.Contains(futureLock.CategoryId) && !publicJson.Contains(futureLock.Answers[0].Text),
            "public category excludes service identity and future category");

        var random = new Random(6281);
        for (int run = 0; run < 250; run++)
        {
            int players = random.Next(2, 7);
            var choices = new string[players][];
            var lines = new List<(string, string, bool)>();
            for (int i = 0; i < players; i++)
            {
                choices[i] = Enumerable.Range(0, random.Next(0, 4)).Select(_ => ((char)('A' + random.Next(5))).ToString()).Distinct().ToArray();
                foreach (string word in choices[i]) lines.Add((i.ToString(), word, true));
            }
            var actual = Award(new ScoringSystem(), Input(1, "c", lines.ToArray()), Enumerable.Range(0, players).Select(x => x.ToString()));
            Check(Score(actual) == Oracle(choices, 0, new string[players]), "oracle run " + run);
        }
        foreach (int distinct in new[] { 20, 200, 2000 })
        {
            var lines = new List<(string, string, bool)>();
            for (int p = 0; p < 20; p++) for (int w = 0; w < distinct; w++) lines.Add((p.ToString("D2"), "Answer" + w.ToString("D5"), true));
            var watch = Stopwatch.StartNew();
            var result = Award(new ScoringSystem(), Input(1, "c", lines.ToArray()), Enumerable.Range(0, 20).Select(x => x.ToString("D2")));
            watch.Stop();
            Check(Score(result) == 200, "20-player exact heavy overlap");
            Console.WriteLine($"20 players x {distinct} answers: {watch.ElapsedMilliseconds} ms");
        }
        var manyUnique = new List<(string, string, bool)>();
        for (int p = 0; p < 20; p++) for (int w = 0; w < 500; w++) manyUnique.Add((p.ToString("D2"), "A" + p.ToString("D2") + "_" + w.ToString("D4"), true));
        var uniqueWatch = Stopwatch.StartNew();
        var uniqueResult = Award(new ScoringSystem(), Input(1, "unique", manyUnique.ToArray()), Enumerable.Range(0, 20).Select(x => x.ToString("D2")));
        uniqueWatch.Stop();
        Check(Score(uniqueResult) == 200, "20-player unique choices");
        Console.WriteLine($"20 players x 500 unique answers: {uniqueWatch.ElapsedMilliseconds} ms");
        Console.WriteLine($"Passed {checks} checks");
    }
}
