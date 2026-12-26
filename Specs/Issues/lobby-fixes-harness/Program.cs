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
        JoinableRoomList();
        HeldSeatEnforcement();
        SeatHoldRules();
        RejoinOffer();
        KickMessage();
        Request15Settings();
        Request15KickInAnyPhase();
        Request15HostChosenSettings();
        Request16HostPassing();
        Request16PlayersPanel();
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
        // Request 15: end votes count from the start of writing; there is no waiting stage after normal time.
        var afterNormalTime = RoundRules.ROUND_INTRO_SECONDS + 5;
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

    // Request 14: the public list shows only rooms with a free seat once held seats count.
    private static void JoinableRoomList()
    {
        Console.WriteLine("== Request 14: joinable-only room list ==");
        Check("a room with a free seat is listed", RoomCapacity.IsListedJoinable(2, 0, 4, false, false));
        Check("players plus held seats at the cap hide the room", !RoomCapacity.IsListedJoinable(3, 1, 4, false, false));
        Check("one held seat below the cap still lists", RoomCapacity.IsListedJoinable(2, 1, 4, false, false));
        Check("a full room is hidden", !RoomCapacity.IsListedJoinable(4, 0, 4, false, false));
        Check("a locked room is hidden", !RoomCapacity.IsListedJoinable(1, 0, 4, true, false));
        Check("a finished room is hidden", !RoomCapacity.IsListedJoinable(1, 0, 4, false, true));
        Equal("held count round-trips", "2", RoomCapacity.FormatHeld(RoomCapacity.ParseHeld(RoomCapacity.FormatHeld(2))));
        Check("a room without the property holds nothing", RoomCapacity.ParseHeld(null) == 0 && RoomCapacity.ParseHeld("x") == 0);
        Check("a negative held count is read as none", RoomCapacity.ParseHeld("-3") == 0);
        Check("the joiner's full message is the old wording", RoomCapacity.FULL_REASON == "That room is full. Try again later." &&
            RoomCapacity.IsFullReason("That room is full. Try again later."));
    }

    // Request 14: held seats count against joiners; a held player still in the room service is counted once.
    private static void HeldSeatEnforcement()
    {
        Console.WriteLine("== Request 14: held seats count as taken ==");
        var members = new HashSet<string> { "host", "ava", "ben" };
        var held = new[] { "ben", "cid" };
        Check("a held player still in the room service is not counted twice",
            RoomCapacity.CountHeldOutside(held, members.Contains) == 1);
        Check("4-seat room, 3 members, 1 held outside: no excess",
            RoomCapacity.CountExcessMembers(3, 1, 4) == 0);
        members.Add("outsider");
        Check("an outsider who takes the held seat is one too many",
            RoomCapacity.CountExcessMembers(members.Count, RoomCapacity.CountHeldOutside(held, members.Contains), 4) == 1);
        Check("the returning held player is no excess",
            RoomCapacity.CountExcessMembers(4, RoomCapacity.CountHeldOutside(new[] { "cid" }, new HashSet<string> { "host", "ava", "ben", "cid" }.Contains), 4) == 0);
        Check("an expired hold frees the seat", RoomCapacity.CountExcessMembers(4, 0, 4) == 0);
    }

    // Request 14: a drop holds the seat for 2 minutes; a voluntary leave, a transfer and a kick hold nothing.
    private static void SeatHoldRules()
    {
        Console.WriteLine("== Request 14: 2-minute held seats ==");
        Check("the hold is 120 s", SeatHolds.HOLD_SECONDS == 120 && RoomCapacity.SEAT_HOLD_SECONDS == 120);
        Check("a drop holds the seat until now + 120 s", SeatHolds.HoldUntil(true, 10) == 130);
        Check("a voluntary leave holds nothing", SeatHolds.HoldUntil(false, 10) == 10);
        var slots = new Dictionary<string, RoundReturnSlot>
        {
            ["dropped"] = new RoundReturnSlot(5, 1, MatchPhase.Waiting, null, SeatHolds.HoldUntil(true, 0), false, false, 0),
            ["left"] = new RoundReturnSlot(6, 1, MatchPhase.Ongoing, null, SeatHolds.HoldUntil(false, 0), true, true, 0),
            ["back"] = new RoundReturnSlot(7, 1, MatchPhase.Waiting, null, SeatHolds.HoldUntil(true, 0), false, false, 0)
        };
        Func<string, bool> admitted = identity => identity == "back";
        Equal("only the dropped, absent player holds a seat", "dropped", string.Join(",", SeatHolds.HeldIdentities(slots, admitted, 1)));
        Equal("the waiting-room hold still runs at 119 s", "dropped", string.Join(",", SeatHolds.HeldIdentities(slots, admitted, 119)));
        Equal("the hold ends at 120 s", "", string.Join(",", SeatHolds.HeldIdentities(slots, admitted, 120)));
        Check("a crashed host gets a held seat on the successor", SeatHolds.HoldsAfterResume("oldhost", "oldhost", false));
        Check("a host that handed over on purpose gets none", !SeatHolds.HoldsAfterResume("oldhost", "oldhost", true));
        Check("other missing players keep theirs during a voluntary transfer", SeatHolds.HoldsAfterResume("ben", "oldhost", true));
    }

    // Request 14: the Rejoin offer lasts while the seat is held and survives an app restart.
    private static void RejoinOffer()
    {
        Console.WriteLine("== Request 14: Rejoin record ==");
        var record = new RejoinRecord("room-1", "Fun | room %", 1000);
        Check("a record round-trips, odd characters included",
            RejoinRecord.TryParse(record.Format(), out var read) && read.RoomId == "room-1" && read.RoomName == "Fun | room %" &&
            read.LastConnectedAt == 1000);
        Check("offered right after the drop", record.SecondsLeft(1000) == 120);
        Check("still offered at 119 s", record.SecondsLeft(1119) == 1);
        Check("gone at 120 s", record.SecondsLeft(1120) == 0);
        Check("gone long after", record.SecondsLeft(5000) == 0);
        Check("an empty or broken record offers nothing", !RejoinRecord.TryParse("", out _) && !RejoinRecord.TryParse("a|b", out _) &&
            !RejoinRecord.TryParse("|name|5", out _) && default(RejoinRecord).SecondsLeft(0) == 0);
    }

    // Request 14, follow-up "kick shown as a drop".
    private static void KickMessage()
    {
        Console.WriteLine("== Request 14: a kick is never shown as a drop ==");
        Equal("a kick within 200 s of a stall shows the kick", RemovalMessage.KICKED, RemovalMessage.ForServiceRemoval(true, 5, "ABC123"));
        Check("a real drop still says dropped", RemovalMessage.ForServiceRemoval(false, 120, "ABC123").StartsWith("The room dropped you"));
        Equal("a removal long after any trouble is a removal", RemovalMessage.BANNED, RemovalMessage.ForServiceRemoval(false, 500, "ABC123"));
        Check("a fresh notice is active", RemovalMessage.IsKickNoticeActive(0) && RemovalMessage.IsKickNoticeActive(59));
        Check("a 61 s old notice is stale", !RemovalMessage.IsKickNoticeActive(61));
        Check("no notice is inactive", !RemovalMessage.IsKickNoticeActive(double.PositiveInfinity));
        Check("kick and ban texts end the Rejoin offer", RemovalMessage.IsKickOrBan(RemovalMessage.KICKED) &&
            RemovalMessage.IsKickOrBan(RemovalMessage.BANNED) && !RemovalMessage.IsKickOrBan("Lost connection to the game."));
    }

    // Request 15: infinite writing time, the removed edit-after-Done setting, and settings that save themselves.
    private static void Request15Settings()
    {
        Console.WriteLine("== Request 15: writing time can be infinite ==");
        var rules = new LobbyRules();
        rules.TryValidate(rules.CreateDefaults(4), null, out var current, out _);
        var infinite = Copy(current);
        infinite.WritingTimeInfinite = true;
        infinite.WritingSeconds = 0;
        Check("infinite writing time is accepted whatever the seconds field holds",
            rules.TryValidate(infinite, current, out var acceptedInfinite, out var infiniteError), infiniteError);
        Check("the accepted infinite settings keep a valid finite fallback",
            acceptedInfinite.WritingTimeInfinite && acceptedInfinite.WritingSeconds == 10, "seconds=" + acceptedInfinite.WritingSeconds);
        Check("infinite forces the hurry-up on without changing the host's own choice",
            acceptedInfinite.HasHurryUp && !acceptedInfinite.TickTickEnabled);
        Check("switching infinite on is a settings change (Ready clears)", !LobbyRules.HaveSameSettings(current, acceptedInfinite));
        var tooShort = Copy(current);
        tooShort.WritingSeconds = 5;
        Check("a finite writing time under 10 s is still rejected", !rules.TryValidate(tooShort, current, out _, out var shortError) &&
            shortError.Contains("infinite"), shortError);
        // A form auto-apply sends the unchanged settings again: Ready must survive it.
        rules.TryValidate(Copy(acceptedInfinite), acceptedInfinite, out var resent, out _);
        Check("re-sending unchanged settings keeps Ready", LobbyRules.HaveSameSettings(acceptedInfinite, resent));
        var plain = new LobbySettings();
        Check("no hurry-up by default", !plain.HasHurryUp);
    }

    // Request 15: the round primitives a kick in any phase composes (MatchSystem.SuspendForKick in writing,
    // ReviewSystem in review; in standings the player only leaves the roster).
    private static void Request15KickInAnyPhase()
    {
        Console.WriteLine("== Request 15: kicking the hurry-up starter or the last writer ==");
        var settings = new LobbySettings { Rounds = 3, WritingSeconds = 60, TickTickEnabled = true, TickTickSeconds = 10 };
        var round = new RoundRules(settings, count => 0);
        round.BeginNextRound(new Dictionary<ulong, string> { [1] = "a", [2] = "b", [3] = "target" }, 0);
        round.SetDone(3, true, 10, out _);
        round.RemoveParticipant(3, 11);
        var afterKick = round.Snapshot();
        Check("kicking the starter keeps the hurry-up running", afterKick.Stage == WritingStage.HurryUp && afterKick.Deadline == 20);
        round.SetDone(1, true, 12, out _);
        Check("the next Done does not restart the hurry-up", round.Snapshot().Deadline == 20 && round.Snapshot().Stage == WritingStage.HurryUp);
        round.RemoveParticipant(2, 13);
        Check("kicking the last writer while everyone else is Done ends writing",
            round.Snapshot().LockReason == WritingLockReason.AllDone, round.Snapshot().LockReason.ToString());
    }

    private static void Request15HostChosenSettings()
    {
        Console.WriteLine("== Request 15 group C: settings chosen on the host screen before the room exists ==");
        var rules = new LobbyRules();
        var chosen = rules.CreateDefaults(2);
        chosen.Rounds = 5;
        chosen.WritingTimeInfinite = true;
        chosen.MaskVulgarWords = false;
        chosen.Categories = chosen.Categories.Take(4).Select(category => new CategorySettings
            { Id = string.Empty, Name = category.Name, Description = "", Examples = "" }).ToArray();
        var initial = rules.CreateInitialSettings(6, chosen);
        Check("the room starts with the host's chosen settings", initial.Rounds == 5 && initial.WritingTimeInfinite &&
            !initial.MaskVulgarWords && initial.Categories.Length == 4 && initial.HasHurryUp);
        Check("the room's capacity comes from the host screen", initial.MaximumPlayers == 6);
        Check("new categories get ids", initial.Categories.All(category => !string.IsNullOrEmpty(category.Id)));
        var tooFew = Copy(chosen);
        tooFew.Categories = tooFew.Categories.Take(2).ToArray();
        var fallback = rules.CreateInitialSettings(6, tooFew);
        Check("settings that would be refused fall back to the defaults", fallback.Rounds == 3 && fallback.Categories.Length == 6);
        Check("no chosen settings means the defaults", rules.CreateInitialSettings(4, null).Categories.Length == 6);
    }

    // Request 16 A
    private static void Request16HostPassing()
    {
        Console.WriteLine("== Request 16 A: silent host and a paused host ==");
        Check("a host quiet for 9 s is not yet silent", !HostHandoverRules.IsHostSilent(9));
        Check("a host quiet for 10 s is silent", HostHandoverRules.IsHostSilent(10));
        Check("a host paused for the clients' timeout hands over", HostHandoverRules.ShouldHandOverAfterPause(30, 30, true, true));
        Check("a short pause (phone locked for a moment) keeps the host", !HostHandoverRules.ShouldHandOverAfterPause(12, 30, true, true));
        Check("a host alone in its room keeps it after any pause", !HostHandoverRules.ShouldHandOverAfterPause(300, 30, true, false));
        Check("a client never hands over", !HostHandoverRules.ShouldHandOverAfterPause(300, 30, false, true));
        Check("no known timeout never hands over", !HostHandoverRules.ShouldHandOverAfterPause(300, 0, true, true));
        Check("a host that left (NGO's shutdown reason) is a host loss", HostHandoverRules.IsHostShutdown("Disconnected due to host shutting down."));
        Check("a kick reason is not a host loss", !HostHandoverRules.IsHostShutdown(RemovalMessage.KICKED));
        Check("no reason is not a host shutdown", !HostHandoverRules.IsHostShutdown(null) && !HostHandoverRules.IsHostShutdown(""));
    }

    private static void Request16PlayersPanel()
    {
        Console.WriteLine("== Request 16 A: Players panel ==");
        var confirm = new NamePlaceThing.UI.KickConfirmation();
        Check("the first tap only arms the row", !confirm.Tap("id:2", 0f) && confirm.ArmedKey(0.5f) == "id:2");
        Check("a second tap on the same row kicks", confirm.Tap("id:2", 1f) && confirm.ArmedKey(1f) == null);
        confirm.Tap("id:2", 10f);
        Check("a tap on another row moves the arm", !confirm.Tap("id:3", 11f) && confirm.ArmedKey(11f) == "id:3");
        Check("the arm runs out after the confirm time", confirm.ArmedKey(11f + NamePlaceThing.UI.KickConfirmation.CONFIRM_SECONDS + 0.1f) == null);
        Check("a tap after the arm ran out arms again", !confirm.Tap("id:3", 20f));
        Equal("a connected player's row", "12 pts  ·  Connected", NamePlaceThing.UI.PlayerRowText.Describe(12, false, false));
        Equal("the host's row", "1 pt  ·  Host", NamePlaceThing.UI.PlayerRowText.Describe(1, true, false));
        Equal("an away player's row", "0 pts  ·  Reconnecting…", NamePlaceThing.UI.PlayerRowText.Describe(0, false, true));
        Equal("kick button before and after the first tap", "Kick/Sure?",
            NamePlaceThing.UI.PlayerRowText.KickLabel(false) + "/" + NamePlaceThing.UI.PlayerRowText.KickLabel(true));
    }

    private static ReviewAnswerSnapshot Find(ReviewSystem review, string text) =>
        review.Snapshot().Answers.FirstOrDefault(answer => answer.Text == text);

    private static LobbySettings Copy(LobbySettings settings) => new LobbySettings
    {
        MaximumPlayers = settings.MaximumPlayers, Rounds = settings.Rounds, WritingSeconds = settings.WritingSeconds,
        ReviewSeconds = settings.ReviewSeconds, TickTickEnabled = settings.TickTickEnabled,
        TickTickSeconds = settings.TickTickSeconds, WritingTimeInfinite = settings.WritingTimeInfinite,
        MaskVulgarWords = settings.MaskVulgarWords,
        Categories = settings.Categories.Select(category => new CategorySettings
            { Id = category.Id, Name = category.Name, Description = category.Description, Examples = category.Examples }).ToArray()
    };
}
