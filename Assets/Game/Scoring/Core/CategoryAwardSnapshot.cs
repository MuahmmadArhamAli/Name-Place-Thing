using System;
namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class CategoryAwardSnapshot
    {
        public string PlayerKey;
        public string DisplayName;
        public string AvatarFace;
        public int AvatarColor;
        public string SelectedAnswer;
        public int Points;
    }
}
