namespace NamePlaceThing.Session
{
    // What the public room list says about a room. Finished rooms stay listed but cannot be joined (QA M7).
    public enum RoomListingStatus : byte
    {
        Waiting,
        Ongoing,
        Finished
    }
}
