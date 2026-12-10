using System;
namespace NamePlaceThing.Answers
{
    [Serializable]
    public sealed class DraftAcknowledgement
    {
        public int Round;
        public string CategoryId;
        public long Version;
        public int NextOffset;
        public bool Committed;
        public string Error;
    }
}
