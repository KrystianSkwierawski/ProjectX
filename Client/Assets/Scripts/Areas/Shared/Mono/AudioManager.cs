using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Shared.Enums;
using UnityEngine;

namespace Assets.Scripts.Areas.Shared.Mono
{
    public class AudioManager : MonoSingleton<AudioManager>
    {
        private const float BackgroundMusicGain = 0.05f;

        protected override bool PersistBetweenScenes => true;

        public readonly IDictionary<AudioTypeEnum, AudioClip> AudioClips = new Dictionary<AudioTypeEnum, AudioClip>();

        private AudioClip[] _musicClips = Array.Empty<AudioClip>();
        private AudioSource _mainAudioSource;
        private AudioSource _musicSource;

        private static float EffectsGain => CharacterSettingsManager.Instance.Preferences.EffectsVolume / 100f;

        private void Update()
        {
            if (_musicSource == null || _musicSource.isPlaying || _musicClips.Length == 0 || AudioListener.pause)
            {
                return;
            }

            _musicSource.clip = _musicClips[UnityEngine.Random.Range(0, _musicClips.Length)];
            _musicSource.Play();
        }

        public void Init(AudioSource audioSource)
        {
            if (audioSource == null || _mainAudioSource == audioSource)
            {
                return;
            }

            if (_musicSource != null)
            {
                _musicSource.Stop();
                Destroy(_musicSource);
            }

            if (AudioClips.Count == 0)
            {
                LoadAudioClips();
            }

            _mainAudioSource = audioSource;
            _musicSource = audioSource.gameObject.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.spatialBlend = 0f;
            ApplyMusicVolume(CharacterSettingsManager.Instance.Preferences.MusicVolume);

            Debug.Log($"AudioManager initialized. Music tracks: {_musicClips.Length}, total clips: {AudioClips.Count}.");
        }

        private void LoadAudioClips()
        {
            foreach (var type in Enum.GetValues(typeof(AudioTypeEnum)).Cast<AudioTypeEnum>())
            {
                var audioClip = type == AudioTypeEnum.None ? null : Resources.Load<AudioClip>($"Audios/{type}");
                if (audioClip != null)
                {
                    AudioClips.Add(type, audioClip);
                }
            }

            _musicClips = AudioClips
                .Where(entry => entry.Key is AudioTypeEnum.BacgroundMusic or AudioTypeEnum.BacgroundMusic2)
                .Select(entry => entry.Value)
                .ToArray();
        }

        internal void ApplyMusicVolume(int volume)
        {
            if (_musicSource != null)
            {
                _musicSource.volume = BackgroundMusicGain * volume / 100f;
            }
        }

        public void TryPlayOneShot(AudioTypeEnum type, float volume = 1f)
        {
            TryPlayOneShot(_mainAudioSource, type, volume);
        }

        public void TryPlayOneShot(AudioSource audioSource, AudioTypeEnum type, float volume = 1f)
        {
            var gain = volume * EffectsGain;

            if (gain > 0f && audioSource != null && AudioClips.TryGetValue(type, out var audioClip))
            {
                audioSource.PlayOneShot(audioClip, gain);
            }
        }

        internal static void PlayEffectAtPoint(AudioClip clip, Vector3 position, float volume)
        {
            var gain = volume * EffectsGain;

            if (gain > 0f && clip != null)
            {
                AudioSource.PlayClipAtPoint(clip, position, gain);
            }
        }
    }
}
