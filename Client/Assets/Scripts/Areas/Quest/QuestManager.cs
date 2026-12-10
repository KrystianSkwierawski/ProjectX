using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Assets.Scripts.Areas.Character;
using Assets.Scripts.Areas.Quest.Enums;
using Assets.Scripts.Areas.Quest.Models;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using UnityEngine;

namespace Assets.Scripts.Areas.Quest
{
    public class QuestManager : Singleton<QuestManager>
    {
        private long _characterQuestsVersion;
        private long _characterQuestsLoadVersion;
        private int? _loadedCharacterId;

        public event Action CharacterQuestsChanged;

        public void NotifyCharacterQuestsChanged()
        {
            CharacterQuestsChanged?.Invoke();
        }

        public QuestDto[] Quests { get; private set; }

        internal LanguageEnum DefinitionLanguage { get; private set; }

        public IList<CharacterQuestDto> CharacterQuests { get; private set; }

        public async UniTask LoadAsync()
        {
            var language = UserManager.Instance.Language;

            var result = await UnityWebRequestHelper.ExecuteGetAsync<GetQuestsDto>("Quests");

            Quests = result.Quests;
            DefinitionLanguage = language;
        }

        internal async UniTask<bool> RefreshLocalizedDefinitionsAsync(int characterId, LanguageEnum language, CancellationToken cancellationToken)
        {
            var definitions = Quests;

            if (definitions == null)
            {
                return false;
            }

            try
            {
                var result = await UnityWebRequestHelper.ExecuteGetAsync<GetQuestsDto>("Quests", log: false, cancellationToken: cancellationToken);

                if (cancellationToken.IsCancellationRequested || Quests != definitions
                    || UserManager.Instance.SelectedCharacterId != characterId || UserManager.Instance.Language != language)
                {
                    return false;
                }

                var localized = result.Quests.ToDictionary(quest => quest.Id);

                if (!definitions.All(quest => localized.ContainsKey(quest.Id)))
                {
                    Debug.LogWarning($"Quest language refresh returned an incomplete catalog. CharacterId: {characterId}, Language: {language}.");

                    return false;
                }

                // Existing NPCs refer to these definitions. Keep their references and gameplay data intact.
                foreach (var quest in definitions)
                {
                    var translation = localized[quest.Id];
                    quest.Title = translation.Title;
                    quest.Description = translation.Description;
                    quest.CompleteDescription = translation.CompleteDescription;
                    quest.StatusText = translation.StatusText;
                }

                DefinitionLanguage = language;
                Debug.Log($"Quest language refreshed. CharacterId: {characterId}, Language: {language}.");

                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Quest language refresh failed. CharacterId: {characterId}, Language: {language}, Error: {exception.Message}.");

                return false;
            }
        }

        public void InvalidatePendingCharacterQuestLoads()
        {
            _characterQuestsVersion++;
        }

        public async UniTask<bool> LoadCharacterQuestsAsync(int characterId, CancellationToken cancellationToken = default)
        {
            var loadVersion = ++_characterQuestsLoadVersion;

            while (true)
            {
                var stateVersion = _characterQuestsVersion;
                var result = await UnityWebRequestHelper.ExecuteGetAsync<GetCharacterQuestsDto>($"CharacterQuests?CharacterId={characterId}", cancellationToken: cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                if (loadVersion != _characterQuestsLoadVersion)
                {
                    UnityEngine.Debug.Log($"Ignoring superseded quest load. CharacterId: {characterId}, Version: {loadVersion}.");

                    return false;
                }

                if (stateVersion != _characterQuestsVersion)
                {
                    UnityEngine.Debug.Log($"Reloading quests after a concurrent server update. CharacterId: {characterId}.");

                    continue;
                }

                ApplyCharacterQuestSnapshot(characterId, result.CharacterQuests);

                return true;
            }
        }

        private void ApplyCharacterQuestSnapshot(int characterId, IList<CharacterQuestDto> snapshot)
        {
            var existing = _loadedCharacterId == characterId && CharacterQuests != null
                ? CharacterQuests.ToDictionary(quest => quest.Id)
                : new Dictionary<int, CharacterQuestDto>();
            var updated = new List<CharacterQuestDto>(snapshot.Count);

            foreach (var incoming in snapshot)
            {
                if (existing.TryGetValue(incoming.Id, out var current) && current.QuestId == incoming.QuestId)
                {
                    current.Status = incoming.Status;
                    current.Progress = incoming.Progress;
                    current.ObjectiveProgress = incoming.ObjectiveProgress;
                    updated.Add(current);
                }
                else
                {
                    updated.Add(incoming);
                }
            }

            CharacterQuests = updated;
            _loadedCharacterId = characterId;

            NotifyCharacterQuestsChanged();
        }

        public async UniTask<CharacterQuestDto> AcceptCharacterQuestAsync(
            QuestEnum questId,
            string playerSessionId,
            CancellationToken cancellationToken = default)
        {
            return await UnityWebRequestHelper.ExecutePostAsync<CharacterQuestDto>("CharacterQuests/Accept", new AcceptCharacterQuestCommand
            {
                QuestId = questId
            }, playerSessionId, cancellationToken: cancellationToken);
        }

        public async UniTask<AddCharacterQuestProgressDto> AddCharacterQuestProgressAsync(int progress, int characterQuestId, string playerSessionId)
        {
            return await UnityWebRequestHelper.ExecutePostAsync<AddCharacterQuestProgressDto>("CharacterQuests/Progress", new AddCharacterQuestProgressCommand
            {
                CharacterQuestId = characterQuestId,
                Progress = progress,
            }, playerSessionId);
        }

        public async UniTask<CheckCharacterQuestProgressDto> CheckProgressAsync(
            QuestEnum questId,
            string requirementId,
            int progress,
            string playerSessionId,
            CancellationToken cancellationToken = default)
        {
            return await UnityWebRequestHelper.ExecutePostAsync<CheckCharacterQuestProgressDto>("CharacterQuests/CheckProgress", new CheckCharacterQuestProgressCommand
            {
                QuestId = questId,
                RequirementId = requirementId,
                Progress = progress,
            }, playerSessionId, cancellationToken: cancellationToken);
        }

        public async UniTask<CompleteCharacterQuestDto> CompleteAsync(
            int characterQuestId,
            string playerSessionId,
            CancellationToken cancellationToken = default)
        {
            return await UnityWebRequestHelper.ExecutePostAsync<CompleteCharacterQuestDto>("CharacterQuests/Complete", new CompleteCharacterQuestCommand
            {
                CharacterQuestId = characterQuestId,
            }, playerSessionId, cancellationToken: cancellationToken);
        }

        public async UniTask<AbandonCharacterQuestDto> AbandonAsync(
            int characterQuestId,
            string playerSessionId,
            CancellationToken cancellationToken = default)
        {
            return await UnityWebRequestHelper.ExecutePostAsync<AbandonCharacterQuestDto>("CharacterQuests/Abandon", new AbandonCharacterQuestCommand
            {
                CharacterQuestId = characterQuestId
            }, playerSessionId, cancellationToken: cancellationToken);
        }
    }
}
