using System;
using Assets.Scripts.Areas.Character.Models;
using Assets.Scripts.Areas.Character.UI;
using Assets.Scripts.Areas.Inventory.Enums;
using Assets.Scripts.Areas.Inventory.Models;

namespace Assets.Scripts.Areas.Inventory.Shared
{
    public sealed class ToolUsableItem : AbstractGearUsableItem
    {
        protected override InventoryItemEnum TemplateType => Item.Type.GetGearSlot();

        protected override GearSlot Slot => TemplateType switch
        {
            InventoryItemEnum.FishingToolTemplate => GearUI.Instance.FishingTool,
            InventoryItemEnum.HerbalismToolTemplate => GearUI.Instance.HerbalismTool,
            InventoryItemEnum.LumberjackToolTemplate => GearUI.Instance.LumberjackTool,
            InventoryItemEnum.MiningToolTemplate => GearUI.Instance.MiningTool,
            _ => throw new InvalidOperationException("Unknown profession tool slot.")
        };

        public ToolUsableItem(InventoryItemDto item, string playerSessionId, ulong ownerClientId)
            : base(item, playerSessionId, ownerClientId)
        {
        }

        protected override InventoryItemDto GetCharacterItem(CharacterDto character) => new InventoryItemDto
        {
            Type = TemplateType switch
            {
                InventoryItemEnum.FishingToolTemplate => character.FishingToolType,
                InventoryItemEnum.HerbalismToolTemplate => character.HerbalismToolType,
                InventoryItemEnum.LumberjackToolTemplate => character.LumberjackToolType,
                InventoryItemEnum.MiningToolTemplate => character.MiningToolType,
                _ => throw new InvalidOperationException("Unknown profession tool slot.")
            },
            Count = 1
        };

        protected override bool Wear(CharacterDto character)
        {
            if (GetCharacterItem(character).Type == Item.Type)
            {
                return false;
            }

            SetTool(character, Item.Type);

            return true;
        }

        protected override bool Unwear(CharacterDto character)
        {
            if (GetCharacterItem(character).Type != Item.Type)
            {
                return false;
            }

            SetTool(character, TemplateType);

            return true;
        }

        private void SetTool(CharacterDto character, InventoryItemEnum type)
        {
            switch (TemplateType)
            {
                case InventoryItemEnum.FishingToolTemplate:
                    character.FishingToolType = type;
                    break;
                case InventoryItemEnum.HerbalismToolTemplate:
                    character.HerbalismToolType = type;
                    break;
                case InventoryItemEnum.LumberjackToolTemplate:
                    character.LumberjackToolType = type;
                    break;
                case InventoryItemEnum.MiningToolTemplate:
                    character.MiningToolType = type;
                    break;
                default:
                    throw new InvalidOperationException("Unknown profession tool slot.");
            }
        }
    }
}
