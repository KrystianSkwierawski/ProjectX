using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;

namespace Assets.Scripts.Areas.Inventory.Shared
{
    public sealed class GatheringPotionUsableItem : AbstractBuffPotionUsableItem
    {
        public const short Bonus = 5;
        public const float Duration = 60f;

        public GatheringPotionUsableItem(
            InventoryItemDto item,
            string playerSessionId,
            ulong ownerClientId,
            ICharacterBuffController buffController)
            : base(item, playerSessionId, ownerClientId, buffController)
        {
        }

        protected override float DurationSeconds => Duration;

        protected override void SetBuff(CharacterDto character, bool active)
        {
            ApplyBuff(character, Item.Type, active);
        }

        public static void ApplyBuff(CharacterDto character, InventoryItemEnum type, bool active)
        {
            var amount = active ? Bonus : (short)0;

            switch (type)
            {
                case InventoryItemEnum.FishingPotion:
                    character.FishingBuff = amount;
                    break;
                case InventoryItemEnum.HerbalismPotion:
                    character.HerbalismBuff = amount;
                    break;
                case InventoryItemEnum.LumberjackPotion:
                    character.LumberjackBuff = amount;
                    break;
                case InventoryItemEnum.MiningPotion:
                    character.MiningBuff = amount;
                    break;
            }
        }
    }
}
