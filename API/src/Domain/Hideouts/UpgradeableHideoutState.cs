using ProjectX.Domain.Crafting;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Inventory;

namespace ProjectX.Domain.Hideouts;

public abstract class UpgradeableHideoutState
{
    public int Level { get; set; } = 1;

    public DateTimeOffset? UpgradeEndsAt { get; set; }

    public long Revision { get; set; }

    public static CraftingRecipeRequirement UpgradeRequirement(HideoutBuildingEnum building, int level) =>
        (building, level) switch
        {
            (HideoutBuildingEnum.Farm, 1) => new([new(InventoryItemEnum.Wood, 10), new(InventoryItemEnum.CopperBar, 2)], 0),
            (HideoutBuildingEnum.Farm, 2) => new([new(InventoryItemEnum.Wood, 20), new(InventoryItemEnum.CopperBar, 5)], 0),
            (_, 1) when UpgradeTime(building, level) > 0 => new([new(InventoryItemEnum.Wood, 2)], 0),
            (_, 2) when UpgradeTime(building, level) > 0 => new([new(InventoryItemEnum.Wood, 4)], 0),
            _ => new([], 0)
        };

    public static int UpgradeTime(HideoutBuildingEnum building, int level)
    {
        if (level >= 3)
        {
            return 0;
        }

        if (building == HideoutBuildingEnum.Farm)
        {
            return level * 30;
        }

        return building == HideoutBuildingEnum.Stash || building.HarvestProfession() != ExperienceTypeEnum.None
            ? level * 5 : 0;
    }

    public string Upgrade(HideoutBuildingEnum building, InventoryState inventory, DateTimeOffset now)
    {
        var duration = UpgradeTime(building, Level);

        if (duration == 0 || UpgradeEndsAt.HasValue)
        {
            return "Unavailable";
        }

        if (!UpgradeRequirement(building, Level).Items.All(x => inventory.Remove(x.Type, x.Count)))
        {
            return "MissingMaterials";
        }

        UpgradeEndsAt = now.AddSeconds(duration);

        return "Applied";
    }

    public bool CompleteUpgrade(DateTimeOffset now)
    {
        if (UpgradeEndsAt is not { } deadline || deadline > now)
        {
            return false;
        }

        Level++;
        UpgradeEndsAt = null;

        return true;
    }
}

public sealed class StashState : UpgradeableHideoutState
{
    public InventoryState Storage { get; set; } = new([]);

    public int Capacity => Level * 24;
}
