using System;
using System.Linq;
using System.Threading;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Quest;
using Assets.Scripts.Areas.Quest.UI;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Assets.Scripts.Areas.Character
{
    public class CharacterSettingsManager : Singleton<CharacterSettingsManager>
    {
        public const int SlotCount = 10;
        private readonly SemaphoreSlim _saveGate = new SemaphoreSlim(1, 1);
        private readonly GameplayPreferences _defaults = new GameplayPreferences();
        private int _appliedTextScale = 100;

        public CharacterSettingsDto Dto { get; private set; }

        public GameplayPreferences Preferences => Dto?.GameplayPreferences ?? _defaults;
        public LanguageEnum NarrationLanguage => Preferences.NarrationLanguage ?? UserManager.Instance.Language;

        internal event Action ActionBarBindingsConfirmed;
        internal event Action<int> VoiceVolumeChanged;
        internal event Action<int> TextScaleChanged;

        public async UniTask LoadAsync(int characterId)
        {
            await _saveGate.WaitAsync();

            try
            {
                Dto = null;

                var dto = await UnityWebRequestHelper.ExecuteGetAsync<CharacterSettingsDto>(
                    $"CharacterSettings?CharacterId={characterId}", log: false);

                if (dto?.CharacterId != characterId || dto.ActionBars?.Length != SlotCount
                    || UserManager.Instance.SelectedCharacterId != characterId)
                {
                    throw new InvalidOperationException("Invalid character settings response.");
                }

                Dto = dto;
                UserManager.Instance.SetCharacterLanguage(dto.Language);
                ApplyPreferences();
                Debug.Log($"Character settings loaded. CharacterId: {characterId}");
            }
            finally
            {
                _saveGate.Release();
            }
        }

        public async UniTask SaveBindingsAsync(InventoryItemEnum[] actionBars, CancellationToken cancellationToken)
        {
            await SaveAsync(actionBars.ToArray(), null, null, cancellationToken);
        }

        public UniTask<bool> SavePreferencesAsync(GameplayPreferences preferences, LanguageEnum language, CancellationToken cancellationToken)
        {
            return SaveAsync(null, preferences.Copy(), language, cancellationToken);
        }

        private async UniTask<bool> SaveAsync(
            InventoryItemEnum[] bindings, GameplayPreferences preferences, LanguageEnum? language, CancellationToken cancellationToken)
        {
            var characterId = UserManager.Instance.SelectedCharacterId;

            await _saveGate.WaitAsync(cancellationToken);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                var previous = Dto;

                if (previous?.CharacterId != characterId || UserManager.Instance.SelectedCharacterId != characterId)
                {
                    return false;
                }

                object request = preferences != null
                    ? new { CharacterId = characterId, Language = language, GameplayPreferences = preferences }
                    : new { CharacterId = characterId, ActionBars = bindings };

                var result = await UnityWebRequestHelper.ExecutePostAsync<CharacterSettingsDto>("CharacterSettings", request,
                    log: false, cancellationToken: cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                if (Dto != previous || UserManager.Instance.SelectedCharacterId != characterId)
                {
                    return false;
                }

                if (result?.CharacterId != characterId || result.ActionBars?.Length != SlotCount
                    || language.HasValue && result.Language != language.Value
                    || preferences != null && (result.GameplayPreferences == null
                        || result.GameplayPreferences.NarrationLanguage != preferences.NarrationLanguage
                        || result.GameplayPreferences.TextScalePercent != preferences.TextScalePercent))
                {
                    throw new InvalidOperationException("Invalid character settings save response.");
                }

                Dto = result;
                ApplyPreferences();
                UserManager.Instance.SetCharacterLanguage(result.Language);
                ActionBarBindingsConfirmed?.Invoke();
                Debug.Log($"Character settings saved. CharacterId: {characterId}, Language: {result.Language}, Preferences: {preferences != null}");

                if ((language.HasValue || previous.Language != result.Language)
                    && QuestManager.Instance.DefinitionLanguage != result.Language)
                {
                    RefreshQuestLanguageAsync(characterId, result.Language, cancellationToken).Forget(exception =>
                        Debug.LogWarning($"Quest UI language refresh failed. CharacterId: {characterId}, Language: {result.Language}, Error: {exception.Message}."));
                }

                return true;
            }
            finally
            {
                _saveGate.Release();
            }
        }

        private static async UniTask RefreshQuestLanguageAsync(int characterId, LanguageEnum language, CancellationToken cancellationToken)
        {
            var refreshed = await QuestManager.Instance.RefreshLocalizedDefinitionsAsync(characterId, language, cancellationToken);

            if (!refreshed || cancellationToken.IsCancellationRequested || UserManager.Instance.SelectedCharacterId != characterId
                || UserManager.Instance.Language != language)
            {
                return;
            }

            QuestUI.Instance?.RefreshLocalizedContent();
            QuestJournalUI.Instance?.Refresh();
        }

        public void Clear()
        {
            Dto = null;
            ApplyPreferences();
        }

        private void ApplyPreferences()
        {
            var settings = Preferences;

            AudioListener.volume = settings.MasterVolume / 100f;
            AudioManager.Instance?.ApplyMusicVolume(settings.MusicVolume);
            VoiceVolumeChanged?.Invoke(settings.VoiceVolume);
            if (_appliedTextScale != settings.TextScalePercent)
            {
                _appliedTextScale = settings.TextScalePercent;
                TextScaleChanged?.Invoke(_appliedTextScale);
            }

            QualitySettings.vSyncCount = settings.VSync ? 1 : 0;
            Application.targetFrameRate = settings.FrameRateLimit == 0 ? -1 : settings.FrameRateLimit;
        }
    }
}
