namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 A: the Players panel's two-tap kick. The first tap on a row's Kick arms that row; a second tap on the
    /// same row within CONFIRM_SECONDS kicks. A tap on another row arms that one instead. Time is passed in, so the rule
    /// has no engine dependency.
    /// </summary>
    public sealed class KickConfirmation
    {
        public const float CONFIRM_SECONDS = 3f;

        private string _armedKey;
        private float _armedUntil;

        /// <summary>The armed row, or null when none is armed or the confirm time ran out.</summary>
        public string ArmedKey(float now)
        {
            return _armedKey != null && now <= _armedUntil ? _armedKey : null;
        }

        /// <summary>True when this tap confirms the kick.</summary>
        public bool Tap(string rowKey, float now)
        {
            if (rowKey != null && ArmedKey(now) == rowKey)
            {
                _armedKey = null;
                return true;
            }
            _armedKey = rowKey;
            _armedUntil = now + CONFIRM_SECONDS;
            return false;
        }

        public void Clear()
        {
            _armedKey = null;
        }
    }
}
