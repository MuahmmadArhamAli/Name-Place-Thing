using System;
namespace NamePlaceThing.Answers
{
    [Serializable]
    public sealed class DraftChunk
    {
        public int Round;
        public string CategoryId;
        public long Version;
        public int Offset;
        public string Text;
        public bool Final;
    }
}
