// Stand-in for the Sessions SDK interface so RecoverySystem compiles outside Unity.
namespace Unity.Services.Multiplayer
{
    public interface IMigrationDataHandler
    {
        void Apply(byte[] migrationData);
        byte[] Generate();
    }
}
