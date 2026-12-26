namespace NamePlaceThing.UI
{
    public interface IRoundIntroMotionHandler
    {
        /// <summary>A letter appeared in the letter draw. pitch drops as the draw slows; the pick has the lowest.</summary>
        void OnDrawLetterShown(float pitch, bool picked);
    }
}
