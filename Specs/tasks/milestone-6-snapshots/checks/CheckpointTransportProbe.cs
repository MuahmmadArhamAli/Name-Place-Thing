using System;
using System.Text;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;
using Unity.Services.Lobbies;
using UnityEngine;

namespace NamePlaceThing.Recovery
{
    // Editor-only architectural probe. Never carries gameplay answers.
    public sealed class CheckpointTransportProbe : IMigrationDataHandler, IRecoveryHandler
    {
        public static ISession Session;
        public static string Status = "idle";
        public static int Generated;
        public static int Applied;
        public static string Received;
        public static int MaxSize;
        public static Task Operation;

        #region Probe
        public static void Host()
        {
            Operation = HostAsync();
        }

        private static async Task HostAsync()
        {
            try
            {
                var options = new SessionOptions { Name = "Checkpoint architectural probe", MaxPlayers = 2, IsPrivate = true };
                options.WithRelayNetwork();
                options.WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.WSS });
                options.WithHostMigration(new CheckpointTransportProbe(), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));
                Session = await MultiplayerService.Instance.CreateSessionAsync(options);
                var info = await LobbyService.Instance.GetMigrationDataInfoAsync(Session.Id);
                MaxSize = info.MaxSize;
                Status = "host code=" + Session.Code + " maxSize=" + MaxSize;
            }
            catch (Exception exception) { Status = exception.ToString(); }
        }

        public static void Join(string code)
        {
            Operation = JoinAsync(code);
        }

        private static async Task JoinAsync(string code)
        {
            try
            {
                var options = new JoinSessionOptions();
                options.WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.WSS });
                options.WithHostMigration(new CheckpointTransportProbe(), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));
                Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, options);
                Status = "joined " + Session.State;
            }
            catch (Exception exception) { Status = exception.ToString(); }
        }

        public static void Transfer()
        {
            Operation = TransferAsync();
        }

        private static async Task TransferAsync()
        {
            try
            {
                var data = new CheckpointTransportProbe().Generate();
                await Session.AsHost().SetHostMigrationDataAsync(data, TimeSpan.FromSeconds(10));
                Status = "confirmed bytes=" + data.Length;
                foreach (var player in Session.Players)
                {
                    if (player.Id == Session.Host) continue;
                    Session.AsHost().Host = player.Id;
                    await Session.AsHost().SavePropertiesAsync();
                    Status += " transferred";
                    break;
                }
            }
            catch (Exception exception) { Status = exception.ToString(); }
        }

        public byte[] Generate()
        {
            Generated++;
            return Encoding.UTF8.GetBytes("checkpoint-probe-v1:" + Generated);
        }

        public void Apply(byte[] migrationData)
        {
            Applied++;
            Received = Encoding.UTF8.GetString(migrationData);
        }
        #endregion
        public string RecoverySourceIdentity => "host";
        public string RecoveryRoomId => "room";
        public bool CanCaptureRecovery => true;
        public Newtonsoft.Json.Linq.JObject CaptureRecoveryState() => RecoveryJson.Capture(new { Canonical = "Apple" });

        public static string RunChecks()
        {
            var settings = new NamePlaceThing.Match.LobbyRules().CreateDefaults(2);
            var identities = new System.Collections.Generic.Dictionary<ulong, string> { { 0, "host" }, { 1, "peer" } };
            var rules = new NamePlaceThing.Match.RoundRules(settings, count => 0);
            rules.BeginNextRound(identities, 10);
            rules.SetDone(1, true, 11, out var error);
            var restoredRules = NamePlaceThing.Match.RoundRules.ImportRecovery(rules.ExportRecovery(12), settings, count => 0, 100);
            if (restoredRules.Snapshot().Participants[1].Done != true ||
                Math.Abs(restoredRules.Snapshot().Deadline - (100 + settings.WritingSeconds - 2)) > 0.01)
                throw new Exception("Writing state/remaining time mismatch.");
            var answer = new NamePlaceThing.Answers.AnswerSystem(1, "A", new[] { "name" });
            var ack = answer.Receive("host", new NamePlaceThing.Answers.DraftChunk
                { Round = 1, CategoryId = "name", Version = 1, Offset = 0, Text = "Apple", Final = true }, true, 1);
            if (!ack.Committed) throw new Exception("Draft fixture failed: " + ack.Error);
            var copy = NamePlaceThing.Answers.AnswerSystem.ImportRecovery(answer.ExportRecovery());
            var stale = copy.Receive("host", new NamePlaceThing.Answers.DraftChunk
                { Round = 1, CategoryId = "name", Version = 1, Offset = 0, Text = "Avocado", Final = true }, true, 2);
            if (stale.Error == null) throw new Exception("Draft version not retained.");
            answer.Lock(); copy.Lock();
            if (copy.CopyLockedAnswers()["host"]["name"][0] != "Apple") throw new Exception("Private draft lost.");
            var review = new NamePlaceThing.Review.ReviewSystem(1, new[] { "name" }, answer.CopyLockedAnswers(), identities, identities);
            review.OpenNext(10, 60);
            var answerId = review.Snapshot().Answers[0].AnswerId;
            review.SetVote(1, 1, "name", answerId, true, 11, out error);
            review.SetDone(1, 1, "name", true, 11, out error);
            var reviewCopy = NamePlaceThing.Review.ReviewSystem.ImportRecovery(review.ExportRecovery(12), 100);
            var reviewed = reviewCopy.Snapshot();
            if (reviewed.Answers[0].InvalidVotes != 1 || reviewed.Answers[0].IsValid || !reviewed.Participants[1].Done || reviewed.Deadline != 158)
                throw new Exception("Review votes/time mismatch.");
            reviewCopy.RemoveParticipant(0);
            if (reviewCopy.Snapshot().Answers[0].Text != "Apple") throw new Exception("Departed author answer lost.");
            var scoring = new NamePlaceThing.Scoring.ScoringSystem();
            var locked = new NamePlaceThing.Review.LockedCategoryResult(1, "name", new[] {
                new NamePlaceThing.Review.LockedReviewAnswer("a", "host", "Apple", true) });
            scoring.CommitCategory(scoring.ScoreLockedCategory(locked, identities.Values));
            var scoreCopy = NamePlaceThing.Scoring.ScoringSystem.ImportRecovery(scoring.ExportRecovery());
            if (scoreCopy.GetStandings(1)[0].TotalPoints != 10 || scoreCopy.ScoreLockedCategory(locked, identities.Values).Awards[0].Points != 10 ||
                scoreCopy.GetStandings(1)[0].TotalPoints != 10) throw new Exception("Score identity/award idempotence lost.");
            var codec = new RecoverySystem(new CheckpointTransportProbe()) { MaximumPayloadBytes = 10000000 };
            var bytes = codec.Generate();
            if (codec.ConfirmedRevision != 0 || !codec.ConfirmStored(bytes) || codec.ConfirmedRevision != 1)
                throw new Exception("Confirmation requires readback.");
            codec.Apply(bytes);
            var first = codec.CopyStagedCheckpoint();
            first.State["Canonical"] = "mutated";
            if ((string)codec.CopyStagedCheckpoint().State["Canonical"] != "Apple") throw new Exception("Mutable import alias.");
            codec.Apply(bytes);
            if (codec.LastError == null) throw new Exception("Duplicate revision accepted.");
            if (!codec.AcceptSuccessorAuthority(2)) throw new Exception("Successor epoch rejected.");
            codec.Apply(bytes);
            if (codec.LastError == null) throw new Exception("Old epoch accepted.");
            var bad = Newtonsoft.Json.Linq.JObject.Parse(Encoding.UTF8.GetString(bytes));
            bad["SchemaVersion"] = 999;
            codec.Apply(Encoding.UTF8.GetBytes(bad.ToString()));
            if (codec.LastError == null) throw new Exception("Unknown schema accepted.");
            return "PASS Writing private drafts/version/time, Review votes/departed answers/time, score restore/idempotence, codec confirmation/stale schema/revision/epoch, detached staged state; bytes=" + bytes.Length;
        }
    }
}
