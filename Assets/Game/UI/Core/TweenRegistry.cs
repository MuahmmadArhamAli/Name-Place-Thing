using System;
using System.Collections.Generic;
using System.Linq;
using DG.Tweening;
using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>Keeps one tween per target and channel, and restores the resting visuals when it ends or is stopped.</summary>
    internal sealed class TweenRegistry
    {
        private readonly Dictionary<(Component Target, MotionChannel Channel), (Tween Tween, Action Restore)> _running = new();

        #region Lifetime
        // Callers must stop the channel before reading resting values, otherwise they capture a half-finished tween.
        public void Play(Component target, MotionChannel channel, Tween tween, Action restore)
        {
            Stop(target, channel);
            tween.SetUpdate(true);
            tween.SetRecyclable(false);
            tween.SetLink(target.gameObject);
            tween.OnComplete(() => Stop(target, channel));
            _running[(target, channel)] = (tween, restore);
        }

        public bool IsPlaying(Component target, MotionChannel channel)
        {
            return _running.ContainsKey((target, channel));
        }

        public void Stop(Component target, MotionChannel channel)
        {
            var key = (target, channel);
            if (!_running.TryGetValue(key, out var entry)) return;

            _running.Remove(key);
            entry.Tween.Kill();
            entry.Restore?.Invoke();
        }

        public void Reset()
        {
            var keys = _running.Keys.ToArray();
            foreach (var key in keys)
                Stop(key.Target, key.Channel);
        }
        #endregion
    }
}
