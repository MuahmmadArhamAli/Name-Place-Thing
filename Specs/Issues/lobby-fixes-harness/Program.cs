using System;
using System.Collections.Generic;
using System.Linq;
using NamePlaceThing.Bootstrap;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Session;

// Checks for the plain C# rules behind the 2026-12-24 lobby fixes. Exit code 0 means every check passed.
internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        SwearFilter();
        CategoryMarkup();
        SettingsComparison();
        RoomListing();
        PendingKickWriting();
        PendingKickReview();
        Console.WriteLine($"\n{_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(string name, bool condition, string detail = "")
    {
        if (condition) _passed++;
        else _failed++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name + (condition || detail.Length == 0 ? "" : "  -> " + detail));
    }

    private static void Equal(string name, string expected, string actual) =>
        Check(name, expected == actual, $"expected \"{expected}\", got \"{actual}\"");

    // QA Low 1
    private static void SwearFilter()
    {
        Console.WriteLine("== Low 1: swear filter inflections ==");
        var masked = new[] { "fuck", "fucked", "fucks", "fucking", "fuckin", "fucker", "fuckers", "motherfucker",
            "shit", "shits", "shitty", "shitting", "shitted", "bullshit", "horseshit", "shithead", "bitch", "bitches",
            "bitching", "bitchy", "asshole", "assholes", "FUCKED", "Shits", "ShItTy" };
        foreach (var word in masked) Equal("masks " + word, "****", VulgarWordMask.Apply(word));
        Equal("masks inside a sentence with punctuation", "Oh ****! You ****.", VulgarWordMask.Apply("Oh shits! You fucked."));
        Equal("masks next to an emoji", "💩****", VulgarWordMask.Apply("💩shits"));
        Equal("masks each hyphenated part", "****-****", VulgarWordMask.Apply("shit-fucked"));
        var harmless = new[] { "shitake", "Shiite", "Shiites", "class", "passage", "assess", "bass", "Scunthorpe",
            "cocktail", "pushit", "unfucked", "fuckedup", "shité", "bitché", "Assholeish", "Dickens", "Sussex", "Hitchcock" };
        foreach (var word in harmless) Equal("keeps " + word, word, VulgarWordMask.Apply(word));
        Equal("null stays null", null, VulgarWordMask.Apply(null));

        // Masking is a display projection on a detached copy: the canonical text that uniqueness and the
        // first-letter rule read is untouched, even when two different answers display the same.
        var snapshot = new LobbySnapshot
        {
            Settings = new LobbySettings { Categories = new[] { new CategorySettings { Id = "c", Name = "Shits", Description = "", Examples = "" } } },
            Players = new[] { new LobbyPlayer { DisplayName = "fucker", AvatarFace = ":)" } },
            AwayPlayers = new[] { new LobbyPlayer { DisplayName = "shitty", AvatarFace = ":)" } },
            Review = new ReviewSnapshot { Answers = new[]
            {
                new ReviewAnswerSnapshot { Text = "Shits", AuthorDisplayName = "a", AuthorAvatarFace = ":)" },
                new ReviewAnswerSnapshot { Text = "Shitty", AuthorDisplayName = "b", AuthorAvatarFace = ":)" }
            } }
        };
        var canonical = snapshot.Review.Answers.Select(answer => answer.Text).ToArray();
        LobbyDisplayProjection.ApplyMask(snapshot);
        Check("display copy masks both answers", snapshot.Review.Answers.All(answer => answer.Text == "****"));
        Check("canonical answers stay distinct (uniqueness)", canonical[0] != canonical[1] &&
            !string.Equals(canonical[0], canonical[1], StringComparison.OrdinalIgnoreCase));
        Check("canonical answers keep their first letter", canonical.All(text => char.ToUpperInvariant(text[0]) == 'S'));
        Equal("away player names are masked too", "****", snapshot.AwayPlayers[0].DisplayName);
    }

    // QA Low 5
    private static void CategoryMarkup()
    {
        Console.WriteLine("== Low 5: rich-text tags in category text ==");
        Equal("strips bold", "Colour", LobbyRules.StripMarkup("<b>Colour</b>"));
        Equal("strips colour with value", "Red", LobbyRules.StripMarkup("<color=#ff0000>Red</color>"));
        Equal("strips size and nested tags", "Big cat", LobbyRules.StripMarkup("<size=500><i>Big</i> cat</size>"));
        Equal("strips noparse escape attempt", "x", LobbyRules.StripMarkup("<noparse></noparse>x"));
        Equal("drops a stray bracket", "a  b", LobbyRules.StripMarkup("a < b"));
        Equal("drops line breaks", "AB", LobbyRules.StripMarkup("A\nB"));
        Equal("keeps plain text", "Things in a kitchen", LobbyRules.StripMarkup("  Things in a kitchen "));

        var rules = new LobbyRules();
        var proposed = rules.CreateDefaults(4);
        proposed.Categories[0].Name = "<b>Colour</b>";
        proposed.Categories[1].Description = "<size=300>huge</size>";
        proposed.Categories[2].Examples = "<sprite=0>";
        Check("settings with tags are accepted", rules.TryValidate(proposed, null, out var accepted, out var error), error);
        Equal("accepted name has no tags", "Colour", accepted?.Categories[0].Name);
        Equal("accepted description has no tags", "huge", accepted?.Categories[1].Description);
        Equal("accepted examples have no tags", "", accepted?.Categories[2].Examples);

        var onlyTags = rules.CreateDefaults(4);
        onlyTags.Categories[0].Name = "<b></b>";
        Check("a name that is only tags is rejected", !rules.TryValidate(onlyTags, null, out _, out _));
        var duplicate = rules.CreateDefaults(4);
        duplicate.Categories[0].Name = "<b>Place</b>";
        Check("a tagged duplicate is rejected", !rules.TryValidate(duplicate, null, out _, out var duplicateError) &&
            duplicateError.Contains("unique"));
    }

    // QA M21
    private static void SettingsComparison()
    {
        Console.WriteLine("== M21: Ready is cleared only by a real settings change ==");
        var rules = new LobbyRules();
        rules.TryValidate(rules.CreateDefaults(4), null, out var current, out _);
        rules.TryValidate(Copy(current), current, out var resaved, out _);
        Check("saving unchanged settings keeps Ready", LobbyRules.HaveSameSettings(current, resaved));
        var trimmed = Copy(current);
        trimmed.Categories[0].Name = "  " + trimmed.Categories[0].Name + "  ";
        rules.TryValidate(trimmed, current, out var normalized, out _);
        Check("whitespace the validator trims away is not a change", LobbyRules.HaveSameSettings(current, normalized));
        var rounds = Copy(current);
        rounds.Rounds++;
        Check("a round-count change clears Ready", !LobbyRules.HaveSameSettings(current, rounds));
        var renamed = Copy(current);
        renamed.Categories[2].Name = "Object";
        rules.TryValidate(renamed, current, out var renamedAccepted, out _);
        Check("a category rename clears Ready", !LobbyRules.HaveSameSettings(current, renamedAccepted));
        var masking = Copy(current);
        masking.MaskVulgarWords = !masking.MaskVulgarWords;
        Check("a masking toggle clears Ready", !LobbyRules.HaveSameSettings(current, masking));
        var added = Copy(current);
        added.Categories = added.Categories.Append(new CategorySettings { Name = "Colour" }).ToArray();
        rules.TryValidate(added, current, out var addedAccepted, out _);
        Check("adding a category clears Ready", !LobbyRules.HaveSameSettings(current, addedAccepted));
    }

    // QA M7
    private static void RoomListing()
    {
        Console.WriteLine("== M7: public room-list status follows the match ==");
        Check("the waiting lobby publishes nothing", !RoomStatusPublication.TryDescribe(MatchPhase.Waiting, 0, out _, out _));
        var published = new List<string>();
        string last = null;
        var timeline = new (MatchPhase Phase, int Round)[]
        {
            (MatchPhase.Waiting, 0), (MatchPhase.Ongoing, 1), (MatchPhase.WritingLocked, 1), (MatchPhase.Review, 1),
            (MatchPhase.ReviewComplete, 1), (MatchPhase.RoundScoreboard, 1), (MatchPhase.Ongoing, 2),
            (MatchPhase.Review, 2), (MatchPhase.RoundScoreboard, 2), (MatchPhase.Ongoing, 3), (MatchPhase.Review, 3),
            (MatchPhase.FinalStandings, 3)
        };
        foreach (var step in timeline)
        {
            if (!RoomStatusPublication.TryDescribe(step.Phase, step.Round, out var status, out var round)) continue;
            var key = RoomStatusPublication.Key(status, round);
            if (key == last) continue;
            published.Add(key);
            last = key;
        }
        Equal("one publication per round, then Finished", "Ongoing:1,Ongoing:2,Ongoing:3,Finished:0", string.Join(",", published));
        Check("an ongoing phase without a round publishes nothing", !RoomStatusPublication.TryDescribe(MatchPhase.Ongoing, 0, out _, out _));
    }

    // QA Low 10: the round and review primitives MatchSystem.SuspendForKick / ResumeAfterFailedKick compose.
    private static void PendingKickWriting()
    {
        Console.WriteLine("== Low 10: a pending kick stops the target's writing Done and end vote ==");
        var settings = new LobbySettings { Rounds = 3, WritingSeconds = 30, TickTickEnabled = true, TickTickSeconds = 10 };
        var round = new RoundRules(settings, count => 0);
        var players = new Dictionary<ulong, string> { [1] = "a", [2] = "b", [3] = "target" };
        round.BeginNextRound(players, 0);
        var afterNormalTime = RoundRules.ROUND_INTRO_SECONDS + 31;
        round.Advance(afterNormalTime);
        round.SetEndVote(1, true, afterNormalTime, out _);
        round.SetEndVote(3, true, afterNormalTime, out _);
        Check("before: the target's end vote counts (2 yes)", round.Snapshot().YesVotes == 2, "yes=" + round.Snapshot().YesVotes);
        round.RemoveParticipant(3, afterNormalTime);
        var suspended = round.Snapshot();
        Check("suspended: the target's vote no longer counts", suspended.YesVotes == 1 && !round.HasParticipant(3),
            "yes=" + suspended.YesVotes);
        Check("suspended: the threshold uses the remaining players", suspended.VoteThreshold == RoundRules.Threshold(2));
        Check("failed kick: the seat comes back", round.RestoreParticipant(1, 3, 3, "target", false, false, 0, afterNormalTime + 1));
        var restored = round.Snapshot().Participants.FirstOrDefault(participant => participant.ClientId == 3);
        Check("failed kick: restored without the old vote", restored != null && !restored.EndVote && !restored.Done);
    }

    private static void PendingKickReview()
    {
        Console.WriteLine("== Low 10: a pending kick stops the target's review votes ==");
        var participants = new Dictionary<ulong, string> { [1] = "author", [2] = "b", [3] = "target" };
        var answers = new Dictionary<string, Dictionary<string, string[]>>
        {
            ["author"] = new() { ["c"] = new[] { "Apple" } },
            ["b"] = new() { ["c"] = new[] { "Avocado" } },
            ["target"] = new() { ["c"] = new[] { "Apricot" } }
        };
        var review = new ReviewSystem(1, new[] { "c" }, answers, participants, participants);
        review.OpenNext(0, 30);
        var apple = review.Snapshot().Answers.First(answer => answer.Text == "Apple").AnswerId;
        review.SetVote(3, 1, "c", apple, true, 1, out _);
        Check("before: the target's invalid vote rejects Apple", !Find(review, "Apple").IsValid);
        review.RemoveParticipant(3);
        Check("suspended: Apple is valid again", Find(review, "Apple").IsValid);
        Check("suspended: the target's own answer stays in review", Find(review, "Apricot") != null);
        Check("failed kick: the target can review again", review.RestoreParticipant(1, 3, "target", 2) && review.HasParticipant(3));
        Check("failed kick: the old vote is not restored", Find(review, "Apple").IsValid && Find(review, "Apple").EligibleOthers == 2);
    }

    private static ReviewAnswerSnapshot Find(ReviewSystem review, string text) =>
        review.Snapshot().Answers.FirstOrDefault(answer => answer.Text == text);

    private static LobbySettings Copy(LobbySettings settings) => new LobbySettings
    {
        MaximumPlayers = settings.MaximumPlayers, Rounds = settings.Rounds, WritingSeconds = settings.WritingSeconds,
        ReviewSeconds = settings.ReviewSeconds, TickTickEnabled = settings.TickTickEnabled,
        TickTickSeconds = settings.TickTickSeconds, EditAfterDone = settings.EditAfterDone,
        MaskVulgarWords = settings.MaskVulgarWords,
        Categories = settings.Categories.Select(category => new CategorySettings
            { Id = category.Id, Name = category.Name, Description = category.Description, Examples = category.Examples }).ToArray()
    };
}
