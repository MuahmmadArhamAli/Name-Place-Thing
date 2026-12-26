namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group D: decides when the visible countdown beeps and when it sounds the alarm. One instance follows
    /// whichever timer is on screen, so two timers never beep together. A countdown is named by a key (phase, round,
    /// category); each of its last seconds beeps once, even if a re-render or a new host shows the same second again
    /// or nudges the deadline back up.
    /// The alarm sounds once per countdown, and only if the countdown was seen running, so a player who joins after
    /// time ran out hears nothing. Time has run out when the clock shows zero, when the host says so (timeUp), or when
    /// the screen moves on to the next countdown at or just before the deadline: the host often ends a phase before a
    /// client's clock has ticked to zero. A countdown that ends early (everyone Done) stays silent.
    /// Request 16 A: only writing countdowns (keys starting "writing:", which include the hurry-up) sound the alarm;
    /// review, scoreboard and other timers only beep in their last seconds.
    /// </summary>
    internal sealed class TimerSoundCues
    {
        private const int NO_SECOND = int.MaxValue;
        // How close to its deadline a countdown may be replaced and still count as run out (covers the client's lag).
        private const double RAN_OUT_WINDOW_SECONDS = 0.75;
        private const double LATE_ALARM_SECONDS = 3;
        public const string WRITING_KEY_PREFIX = "writing:";

        private string _key;
        private double _deadline;
        private bool _alarmWhenUp;
        private int _lowestSecond = NO_SECOND;
        private bool _sawRunning;
        private bool _alarmed;

        #region Cues
        /// <summary>
        /// secondsLeft is the whole seconds shown, or -1 while the clock is not counting. deadline is the countdown's end
        /// in server time (double.MaxValue when it has none). timeUp says the host ended it because time ran out.
        /// Whether its end sounds the alarm follows from the key (AlarmsWhenUp).
        /// </summary>
        public TimerCue Tick(string key, int secondsLeft, double deadline, double serverTime, bool timeUp)
        {
            var cue = TimerCue.None;
            if (key != _key)
            {
                if (PreviousRanOut(serverTime)) cue |= TimerCue.Alarm;
                Follow(key, AlarmsWhenUp(key));
            }
            _deadline = deadline;

            if (timeUp || secondsLeft == 0) return cue | TimeUp();
            if (secondsLeft < 0) return cue;

            _sawRunning = true;
            if (secondsLeft > TimerView.URGENT_SECONDS) return cue;
            if (secondsLeft >= _lowestSecond) return cue;

            _lowestSecond = secondsLeft;
            return cue | TimerCue.Beep;
        }

        /// <summary>Request 16 A: true only for writing countdowns.</summary>
        public static bool AlarmsWhenUp(string key)
        {
            return key != null && key.StartsWith(WRITING_KEY_PREFIX, System.StringComparison.Ordinal);
        }

        /// <summary>Forgets the followed countdown, for example when the player leaves the room.</summary>
        public void Reset()
        {
            _key = null;
            _deadline = double.MaxValue;
            _alarmWhenUp = false;
            _lowestSecond = NO_SECOND;
            _sawRunning = false;
            _alarmed = false;
        }

        private void Follow(string key, bool alarmWhenUp)
        {
            Reset();
            _key = key;
            _alarmWhenUp = alarmWhenUp;
        }

        private bool PreviousRanOut(double serverTime)
        {
            if (_key == null || !_sawRunning || _alarmed || !_alarmWhenUp) return false;

            bool reachedDeadline = serverTime >= _deadline - RAN_OUT_WINDOW_SECONDS;
            // Long after the deadline (the screen was not shown at the time) the alarm would only confuse.
            bool stillFresh = serverTime <= _deadline + LATE_ALARM_SECONDS;
            return reachedDeadline && stillFresh;
        }

        private TimerCue TimeUp()
        {
            _lowestSecond = 0;
            if (!_sawRunning || _alarmed) return TimerCue.None;

            _alarmed = true;
            if (!_alarmWhenUp) return TimerCue.None;
            return TimerCue.Alarm;
        }
        #endregion
    }
}
