using System;
using Assets.Scripts.Areas.Character.Enums;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Shared;
using Assets.Scripts.Areas.Professions;
using UnityEditor;
using UnityEngine;

namespace ProjectX.Editor
{
    public static class GatheringToolValidation
    {
        [MenuItem("ProjectX/Professions/Validate Gathering Tools")]
        public static void Run()
        {
            var professions = new[] { ExperienceTypeEnum.Fishing, ExperienceTypeEnum.Herbalism,
                ExperienceTypeEnum.Lumberjack, ExperienceTypeEnum.Mining };
            var basic = new[] { InventoryItemEnum.BasicFishingRod, InventoryItemEnum.BasicSickle,
                InventoryItemEnum.BasicAxe, InventoryItemEnum.BasicPickaxe };
            var fine = new[] { InventoryItemEnum.FineFishingRod, InventoryItemEnum.FineSickle,
                InventoryItemEnum.FineAxe, InventoryItemEnum.FinePickaxe };

            var potions = new[] { InventoryItemEnum.FishingPotion,
                InventoryItemEnum.HerbalismPotion,
                InventoryItemEnum.LumberjackPotion,
                InventoryItemEnum.MiningPotion };

            var basicCharacter = new CharacterDto
            {
                FishingToolType = basic[0],
                HerbalismToolType = basic[1],
                LumberjackToolType = basic[2],
                MiningToolType = basic[3],
            };

            var character = new CharacterDto
            {
                FishingToolType = fine[0],
                HerbalismToolType = fine[1],
                LumberjackToolType = fine[2],
                MiningToolType = fine[3],
            };

            for (var index = 0; index < professions.Length; index++)
            {
                var profession = professions[index];
                Require(GatheringTools.GetTool(character, profession) == fine[index], "Own equipped tool lookup");
                Require(GatheringTools.GetTool(null, profession) == InventoryItemEnum.None, "Missing character fails closed");
                Require(!GatheringTools.Matches(InventoryItemEnum.None, profession), "Empty slot rejected");
                Require(!GatheringTools.Matches(InventoryItemEnum.Fish, profession), "Non-tool rejected");
                Require(!GatheringTools.Matches(basic[index].GetGearSlot(), profession), "Slot template rejected");

                for (var other = 0; other < professions.Length; other++)
                {
                    Require(GatheringTools.Matches(basic[index], professions[other]) == (index == other), "Basic tool profession isolation");
                    Require(GatheringTools.Matches(fine[index], professions[other]) == (index == other), "Fine tool profession isolation");
                }

                var basicStat = GatheringTools.GetStat(basicCharacter, profession);
                var fineStat = GatheringTools.GetStat(character, profession);
                Require(basicStat == 10 && fineStat == 30, "Tool rarity grants the matching profession stat");
                Require(Mathf.Abs(GatheringTools.Duration(3f, basicStat) - 3f / 1.1f) < 0.0001f, "Common ten percent speed");
                Require(Mathf.Abs(GatheringTools.Duration(3f, fineStat) - 3f / 1.3f) < 0.0001f, "Rare thirty percent speed");

                GatheringPotionUsableItem.ApplyBuff(character, potions[index], true);
                Require(GatheringTools.GetStat(character, profession) == 35, "Potion adds five points");
                Require(Mathf.Abs(GatheringTools.Duration(3f, GatheringTools.GetStat(character, profession)) - 3f / 1.35f) < 0.0001f, "Potion contributes five percent speed");

                GatheringPotionUsableItem.ApplyBuff(character, potions[index], true);
                for (var other = 0; other < professions.Length; other++)
                {
                    Require(GatheringTools.GetStat(character, professions[other]) == (index == other ? 35 : 30), "Refreshed potion does not stack or affect other professions");
                }

                GatheringPotionUsableItem.ApplyBuff(character, potions[index], false);
                Require(GatheringTools.GetStat(character, profession) == 30, "Removal restores the equipment stat");
            }

            var cast = new GatheringCast();
            Require(!cast.Active, "Fresh spawn has no accepted gathering claim");
            Require(!cast.Complete(null, null, character, ExperienceTypeEnum.Mining, 2f), "Forged completion without begin rejected");
            cast.Cancel();
            Require(!cast.Active, "Cancellation clears claim");

            Debug.Log("GATHERING_TOOLS_VALIDATED: four equipment slots, profession isolation, speed formula and missing begin rejection. Live timing/input/Netcode behavior still requires smoke testing.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
