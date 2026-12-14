using System;

namespace NamePlaceThing.Review
{
    [Serializable]
    public sealed class ReviewSnapshot
    {
        public int Round;
        public string CategoryId;
        public double Deadline;
        public ReviewAnswerSnapshot[] Answers = Array.Empty<ReviewAnswerSnapshot>();
        public ReviewParticipantSnapshot[] Participants = Array.Empty<ReviewParticipantSnapshot>();
    }
}
