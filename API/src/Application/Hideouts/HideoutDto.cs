using ProjectX.Application.CharacterInventories.Queries.GetCharacterInventory;
using ProjectX.Domain.Crafting;
using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;

namespace ProjectX.Application.Hideouts;

public class HideoutDto
{
    public string Outcome { get; set; } = "Applied";

    public DateTimeOffset CurrentTime { get; set; }

    public byte HerbalismLevel { get; set; }

    public byte MiningLevel { get; set; }

    public byte LumberjackLevel { get; set; }

    public HideoutBuildingDto[] Buildings { get; set; } = [];

    public CharacterInventoryDto? CharacterInventory { get; set; }
}

public class HideoutBuildingDto
{
    public HideoutBuildingEnum Id { get; set; }

    public required string Name { get; set; }

    public required CraftingRecipeRequirement Requirement { get; set; }

    public int BuildTime { get; set; }

    public DateTimeOffset? BuildStartedAt { get; set; }

    public DateTimeOffset? BuildEndsAt { get; set; }

    public FarmStateDto? Farm { get; set; }

    public FarmStateDto? Resource { get; set; }

    public StashStateDto? Stash { get; set; }

    public InventoryItemEnum HarvestItem { get; set; }

    public CraftingRecipeRequirement UpgradeRequirement { get; set; } = new([], 0);

    public int UpgradeTime { get; set; }
}

public class FarmStateDto
{
    public int Level { get; set; }

    public DateTimeOffset? UpgradeEndsAt { get; set; }

    public long Revision { get; set; }

    public FarmSlot[] Slots { get; set; } = [];

    public int Capacity { get; set; }
}

public class StashStateDto
{
    public int Level { get; set; }

    public DateTimeOffset? UpgradeEndsAt { get; set; }

    public long Revision { get; set; }

    public int Capacity { get; set; }
}
