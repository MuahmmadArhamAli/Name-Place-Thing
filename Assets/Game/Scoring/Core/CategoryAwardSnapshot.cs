using System;
namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class CategoryAwardSnapshot
    {
        public string PlayerKey;
        public string DisplayName;
        public string SelectedAnswer;
        public int Points;
    }
}
