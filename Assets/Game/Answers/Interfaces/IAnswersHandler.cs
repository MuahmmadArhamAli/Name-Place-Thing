namespace NamePlaceThing.Answers
{
    public interface IAnswersHandler
    {
        void SendDraftChunk(DraftChunk chunk);
        void SendAcknowledgedDone();
        void OnDraftsChanged();
    }
}
