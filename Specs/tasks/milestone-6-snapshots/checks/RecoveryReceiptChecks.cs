using System;
using System.Text;
using Newtonsoft.Json.Linq;

namespace NamePlaceThing.Recovery
{
    public sealed class RecoveryReceiptChecks : IRecoveryHandler
    {
        public string RecoverySourceIdentity => "host";
        public string RecoveryRoomId => "room";
        public bool CanCaptureRecovery => true;
        public JObject CaptureRecoveryState() => RecoveryJson.Capture(new { Phase = "Writing", PrivateDraft = "Apple" });

        public static string Run()
        {
            var codec = new RecoverySystem(new RecoveryReceiptChecks()) { MaximumPayloadBytes = 10000000 };
            var first = codec.Generate();
            var second = codec.Generate();
            if (codec.ConfirmedRevision != 0 || !codec.ConfirmStored(first) || codec.ConfirmedRevision != 1)
                throw new Exception("Known older complete receipt was not confirmed.");
            var forged = JObject.Parse(Encoding.UTF8.GetString(second));
            forged["State"]["PrivateDraft"] = "Tampered";
            if (codec.ConfirmStored(Encoding.UTF8.GetBytes(forged.ToString())))
                throw new Exception("Changed body was confirmed.");
            if (!codec.ConfirmStored(second) || codec.ConfirmedRevision != 2)
                throw new Exception("Known exact body was not confirmed.");
            var third = codec.Generate();
            for (var index = 0; index < 8; index++) codec.Generate();
            if (codec.ConfirmStored(third)) throw new Exception("Evicted receipt was confirmed.");
            codec.Reset();
            if (codec.ConfirmStored(first)) throw new Exception("Reset retained old receipt identity.");
            return "PASS delayed exact receipt; tampered body rejected; bounded eight-digest eviction; reset clears receipts";
        }
    }
}
