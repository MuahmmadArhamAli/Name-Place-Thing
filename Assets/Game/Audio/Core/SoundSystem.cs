using System.Collections.Generic;
using UnityEngine;

namespace NamePlaceThing.Audio
{
    /// <summary>
    /// Request 15 group D: the game's only sound player. A few voices for the beep, so quick beeps (the letter draw)
    /// can overlap at their own pitch, and one voice for the alarm. Callers say what to play; this decides how.
    /// </summary>
    public sealed class SoundSystem : MonoBehaviour
    {
        private const int BEEP_VOICES = 6;
        private const float BEEP_VOLUME = 0.8f;
        private const float ALARM_VOLUME = 1f;

        [SerializeField] private AudioClip Beep;
        [SerializeField] private AudioClip Alarm;
        // Writes one console line per sound (time, clip, pitch, reason), for testing.
        [SerializeField] private bool LogPlays;

        private readonly List<AudioSource> _beepVoices = new();
        private AudioSource _alarmVoice;
        private int _nextBeepVoice;

        public bool IsLogging => LogPlays;

        public void Initialize()
        {
            for (int i = 0; i < BEEP_VOICES; i++)
                _beepVoices.Add(CreateVoice(BEEP_VOLUME));
            _alarmVoice = CreateVoice(ALARM_VOLUME);
        }

        #region Playback
        public void PlayBeep(float pitch, string reason)
        {
            if (Beep == null || _beepVoices.Count == 0) return;

            var voice = _beepVoices[_nextBeepVoice];
            _nextBeepVoice = (_nextBeepVoice + 1) % _beepVoices.Count;
            voice.Stop();
            voice.clip = Beep;
            voice.pitch = pitch;
            voice.Play();
            Report(Beep, pitch, reason);
        }

        public void PlayAlarm(string reason)
        {
            if (Alarm == null || _alarmVoice == null) return;

            _alarmVoice.Stop();
            _alarmVoice.clip = Alarm;
            _alarmVoice.pitch = 1f;
            _alarmVoice.Play();
            Report(Alarm, 1f, reason);
        }

        /// <summary>Silences everything, for example when the player leaves the room.</summary>
        public void StopAll()
        {
            foreach (var voice in _beepVoices)
                voice.Stop();
            if (_alarmVoice != null) _alarmVoice.Stop();
        }

        public void SetLogging(bool logging)
        {
            LogPlays = logging;
        }

        private void Report(AudioClip clip, float pitch, string reason)
        {
            if (!LogPlays) return;

            string time = Time.realtimeSinceStartup.ToString("0.00");
            Debug.Log("[Sound] t=" + time + " clip=" + clip.name + " pitch=" + pitch.ToString("0.00") + " reason=" + reason);
        }
        #endregion

        #region Setup
        private AudioSource CreateVoice(float volume)
        {
            var voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.loop = false;
            voice.spatialBlend = 0f;
            voice.volume = volume;
            return voice;
        }
        #endregion
    }
}
