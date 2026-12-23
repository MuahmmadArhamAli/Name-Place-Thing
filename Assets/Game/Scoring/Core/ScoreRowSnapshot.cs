using System;
namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class ScoreRowSnapshot
    {
        public string PlayerKey;
        public string DisplayName;
        public string AvatarFace;
        public int AvatarColor;
        public int RoundPoints;
        public int TotalPoints;
        public int Rank;
    }
}
