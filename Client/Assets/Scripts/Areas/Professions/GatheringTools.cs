using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Shared.Enums;
using Assets.Scripts.Areas.Shared.Mono;
using Assets.Scripts.Areas.Shared.UI;
using Cysharp.Threading.Tasks;

namespace Assets.Scripts.Areas.Professions
{
    public static class GatheringTools
    {
        public static InventoryItemEnum GetTool(CharacterDto character, ExperienceTypeEnum profession) => profession switch
        {
            ExperienceTypeEnum.Fishing => character?.FishingToolType ?? InventoryItemEnum.None,
            ExperienceTypeEnum.Herbalism => character?.HerbalismToolType ?? InventoryItemEnum.None,
            ExperienceTypeEnum.Lumberjack => character?.LumberjackToolType ?? InventoryItemEnum.None,
            ExperienceTypeEnum.Mining => character?.MiningToolType ?? InventoryItemEnum.None,
            _ => InventoryItemEnum.None,
        };

        public static bool Matches(InventoryItemEnum tool, ExperienceTypeEnum profession)
        {
            var slot = profession switch
            {
                ExperienceTypeEnum.Fishing => InventoryItemEnum.FishingToolTemplate,
                ExperienceTypeEnum.Herbalism => InventoryItemEnum.HerbalismToolTemplate,
                ExperienceTypeEnum.Lumberjack => InventoryItemEnum.LumberjackToolTemplate,
                ExperienceTypeEnum.Mining => InventoryItemEnum.MiningToolTemplate,
                _ => InventoryItemEnum.None,
            };

            return tool.IsTool() && tool.GetGearSlot() == slot;
        }

        public static int GetStat(CharacterDto character, ExperienceTypeEnum profession) => profession switch
        {
            ExperienceTypeEnum.Fishing => character.EffectiveFishing,
            ExperienceTypeEnum.Herbalism => character.EffectiveHerbalism,
            ExperienceTypeEnum.Lumberjack => character.EffectiveLumberjack,
            ExperienceTypeEnum.Mining => character.EffectiveMining,
            _ => 0,
        };

        public static float Rate(int stat) => 1f + stat / 100f;

        public static float Duration(float baseDuration, int stat) => baseDuration / Rate(stat);

        public static bool Require(CharacterDto character, ExperienceTypeEnum profession, bool showFailure)
        {
            if (Matches(GetTool(character, profession), profession))
            {
                return true;
            }

            if (showFailure)
            {
                ShowFailure(profession);
            }

            return false;
        }

        public static void ShowFailure(ExperienceTypeEnum profession)
        {
            var label = TranslateManager.Instance.GetByKey("Profession" + profession);
            var message = string.Format(TranslateManager.Instance.GetByKey(TranslateKeyEnum.ProfessionToolRequired), label);
            LogUI.Instance.ShowAsync(message, color: ColorUI.Red).Forget();
            AudioManager.Instance.TryPlayOneShot(AudioTypeEnum.CastingFailed, 0.1f);
        }
    }
}
