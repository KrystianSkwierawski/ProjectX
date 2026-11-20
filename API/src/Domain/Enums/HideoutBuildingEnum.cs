using System.Reflection;
using ProjectX.Domain.Attributes;

namespace ProjectX.Domain.Enums;

public enum HideoutBuildingEnum
{
    None = 0,

    [HideoutBuildingParameters([InventoryItemEnum.Chamomile], [5], BuildTime = 5)]
    Farm = 1,

    [HideoutBuildingParameters([InventoryItemEnum.Chamomile], [2], BuildTime = 5)]
    Alchemy = 2,

    [HideoutBuildingParameters([InventoryItemEnum.CopperOre], [2], BuildTime = 5)]
    Blacksmithing = 3,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    Cooking = 4,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    Forestry = 5,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    FishingPond = 6,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    PurpleMine = 7,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    WhiteMine = 8,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    CopperMine = 9,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    BlackMine = 10,

    [HideoutBuildingParameters([InventoryItemEnum.Wood], [2], BuildTime = 5)]
    Stash = 11
}

public static class HideoutBuildingEnumExtensions
{
    public static HideoutBuildingParametersAttribute GetParameters(this HideoutBuildingEnum value)
    {
        var member = value
            .GetType()
            .GetMember(value.ToString())
            .First();

        return member.GetCustomAttribute<HideoutBuildingParametersAttribute>() ?? throw new ArgumentNullException(nameof(value));
    }

    public static InventoryItemEnum HarvestItem(this HideoutBuildingEnum building) => building switch
    {
        HideoutBuildingEnum.PurpleMine => InventoryItemEnum.PurpleOre,
        HideoutBuildingEnum.WhiteMine => InventoryItemEnum.WhiteOre,
        HideoutBuildingEnum.CopperMine => InventoryItemEnum.CopperOre,
        HideoutBuildingEnum.BlackMine => InventoryItemEnum.BlackOre,
        _ => InventoryItemEnum.None
    };

    public static ExperienceTypeEnum HarvestProfession(this HideoutBuildingEnum building) => building switch
    {
        HideoutBuildingEnum.Farm => ExperienceTypeEnum.Herbalism,
        HideoutBuildingEnum.Forestry => ExperienceTypeEnum.Lumberjack,
        _ when building.HarvestItem() != InventoryItemEnum.None => ExperienceTypeEnum.Mining,
        _ => ExperienceTypeEnum.None
    };
}
