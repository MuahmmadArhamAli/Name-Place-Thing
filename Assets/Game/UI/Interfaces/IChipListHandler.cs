namespace NamePlaceThing.UI
{
    public interface IChipListHandler
    {
        /// <summary>A chip was added or removed (typingOnly false), or only the text being typed for a new chip
        /// changed (typingOnly true).</summary>
        void OnChipsChanged(ChipList list, bool typingOnly);
    }
}
