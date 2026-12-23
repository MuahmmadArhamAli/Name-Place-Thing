using System;
using System.Collections.Generic;
using System.Linq;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;
using UnityEngine;

static CategoryScoreResult Award(ScoringSystem scoring, LockedCategoryResult locked, IEnumerable<string> identities)
{
    var result = scoring.ScoreLockedCategory(locked, identities);
    scoring.CommitCategory(result);
    return result;
}

static void Check(bool condition, string description)
{
    if (!condition) throw new Exception(description);
}

Check(VulgarWordMask.Apply("FuCk! BITCH, ShIt? asshole; fucking bullshit") ==
    "****! ****, ****? ****; **** ****", "mixed case, punctuation, all seed terms");
const string safe = "safe shitake aShIt fuck2 1shit caféshit shit９ 𐐀shit shit𐐀";
Check(VulgarWordMask.Apply(safe) == safe, "safe text and adjacent letters and digits");
Check(VulgarWordMask.Apply("<b>shit</b>") == "<b>****</b>", "surrounding literal characters");

var rules = new LobbyRules();
var settings = rules.CreateDefaults(2);
Check(settings.MaskVulgarWords, "default enabled");
settings.MaskVulgarWords = false;
Check(rules.TryValidate(settings, settings, out var disabled, out _) && !disabled.MaskVulgarWords,
    "settings validation preserves explicit opt-out");
settings.MaskVulgarWords = true;
settings.Categories[0].Name = "Fuck";
settings.Categories[0].Description = "Description: shit";
settings.Categories[0].Examples = "Example: asshole";
settings.Categories[1].Name = "Fucking";
Check(rules.TryValidate(settings, settings, out var accepted, out _), "canonical category names are distinct");

var answers = new[]
{
    new LockedReviewAnswer("first-answer", "one", "Fuck", true),
    new LockedReviewAnswer("second-answer", "two", "Fucking", true)
};
var locked = new LockedCategoryResult(1, accepted.Categories[0].Id, answers);
var identities = new[] { "one", "two" };
var keys = new Dictionary<string, string> { ["one"] = "p1", ["two"] = "p2" };
var labels = new Dictionary<string, string> { ["one"] = "Fuck", ["two"] = "Fucking" };
var score = Award(new ScoringSystem(), locked, identities);
var category = CategoryScoreSnapshot.Create(score, locked, keys, labels);
var rows = new[] { new ScoreRowSnapshot { PlayerKey = "p1", DisplayName = "Fuck", RoundPoints = 10 } };
var snapshot = new LobbySnapshot
{
    Settings = accepted,
    Players = new[] { new LobbyPlayer { PlayerKey = "p1", DisplayName = "Fuck", IsReady = true } },
    Review = new ReviewSnapshot
    {
        Answers = new[]
        {
            new ReviewAnswerSnapshot { AnswerId = "first-answer", AuthorDisplayName = "Fuck", Text = "Fuck", InvalidVotes = 1 }
        }
    },
    CompletedCategories = new[] { category },
    Standings = rows
};
var projected = JsonUtility.FromJson<LobbySnapshot>(JsonUtility.ToJson(snapshot));
LobbyDisplayProjection.ApplyMask(projected);
var published = projected.CompletedCategories[0];
Check(projected.Settings.MaskVulgarWords && projected.Settings.Categories[0].Id == accepted.Categories[0].Id &&
    projected.Settings.Categories[0].Name == "****" && projected.Settings.Categories[1].Name == "****" &&
    projected.Settings.Categories[0].Description == "Description: ****" &&
    projected.Settings.Categories[0].Examples == "Example: ****", "all category display fields projected");
Check(projected.Players[0].DisplayName == "****" && projected.Players[0].PlayerKey == "p1" &&
    projected.Players[0].IsReady && projected.Review.Answers[0].AuthorDisplayName == "****" &&
    projected.Review.Answers[0].Text == "****" && projected.Review.Answers[0].InvalidVotes == 1 &&
    projected.Standings[0].DisplayName == "****" && projected.Standings[0].RoundPoints == 10,
    "display names, review text, votes and standings");
Check(published.Decisions.All(decision => decision.Text == "****" && decision.IsValid) &&
    published.Awards.All(award => award.SelectedAnswer == "****" && award.Points == 10),
    "both distinct canonical answers earn unique points when their displays match");
Check(category.Awards.Select(award => award.SelectedAnswer).SequenceEqual(new[] { "Fuck", "Fucking" }) &&
    accepted.Categories[0].Name == "Fuck" && snapshot.Review.Answers[0].Text == "Fuck",
    "canonical settings, answers and awards survive projection");

var history = new HistorySystem();
var summary = new HistoryRoundSummary { Round = 1, Letter = "F", PublishedRevision = 7 };
Check(history.Record(new HistoryRound
{
    Summary = summary,
    Categories = new[] { new HistoryCategory { Label = accepted.Categories[0].Name, Result = category } },
    Standings = rows
}), "history accepted");
var detail = history.ReadRound(1, 7, VulgarWordMask.Apply);
Check(detail.Categories[0].Label == "****" &&
    JsonUtility.ToJson(detail.Categories[0].Result) == JsonUtility.ToJson(published) &&
    detail.Standings[0].DisplayName == "****", "history agrees with current score projection");

var chat = new ChatSystem();
var start = chat.Admit(1);
Check(chat.TryAccept("one", "Fuck", "<b>shit</b>", 1, out _), "chat accepted");
var transcript = new ChatTranscript();
foreach (var mask in new[] { true, false, true })
{
    var delivery = chat.SerializeChunks("test-room", start, chat.Count,
        text => mask ? VulgarWordMask.Apply(text) : text).Single();
    transcript.Merge(JsonUtility.FromJson<ChatBatch>(delivery).Messages);
    var message = transcript.Messages.Single();
    Check(message.Sequence == 1 && message.Author == (mask ? "****" : "Fuck") &&
        message.Text == (mask ? "<b>****</b>" : "<b>shit</b>"), "retained chat reprojects across toggles");
}

Console.WriteLine("Masking checks passed.");
