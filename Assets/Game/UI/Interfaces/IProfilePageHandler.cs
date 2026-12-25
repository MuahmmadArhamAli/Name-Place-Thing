using NamePlaceThing.Match;

namespace NamePlaceThing.UI
{
    public interface IProfilePageHandler
    {
        void OnProfileConfirmed(PlayerProfile profile);
        void OnProfileCancelled();
    }
}
