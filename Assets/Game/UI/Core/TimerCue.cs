using System;

namespace NamePlaceThing.UI
{
    /// <summary>The sounds a countdown asks for on this clock tick. One tick can end one countdown and beep in the next.</summary>
    [Flags]
    internal enum TimerCue
    {
        None = 0,
        Beep = 1,
        Alarm = 2
    }
}
