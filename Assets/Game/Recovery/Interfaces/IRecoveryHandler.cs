using Newtonsoft.Json.Linq;
namespace NamePlaceThing.Recovery
{
    public interface IRecoveryHandler
    {
        JObject CaptureRecoveryState();
        string RecoverySourceIdentity { get; }
        string RecoveryRoomId { get; }
        bool CanCaptureRecovery { get; }
    }
}
