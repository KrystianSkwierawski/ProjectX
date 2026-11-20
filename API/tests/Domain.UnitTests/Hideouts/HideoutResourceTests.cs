using ProjectX.Domain.Enums;
using ProjectX.Domain.Hideouts;

namespace ProjectX.Domain.UnitTests.Hideouts;

public class HideoutResourceTests
{
    [Theory]
    [InlineData(InventoryItemEnum.OakSeed, InventoryItemEnum.OakWood)]
    [InlineData(InventoryItemEnum.BirchSeed, InventoryItemEnum.BirchWood)]
    [InlineData(InventoryItemEnum.PineSeed, InventoryItemEnum.PineWood)]
    public void Forestry_MapsOnlyTreeSeedsToTheirOwnWood(InventoryItemEnum seed, InventoryItemEnum wood)
    {
        Assert.Equal(wood, FarmState.Product(HideoutBuildingEnum.Forestry, seed));
        Assert.Equal(InventoryItemEnum.None, FarmState.Product(HideoutBuildingEnum.Farm, seed));
        Assert.Equal(InventoryItemEnum.None, FarmState.Product(HideoutBuildingEnum.Forestry, InventoryItemEnum.ChamomileSeed));
    }

    [Theory]
    [InlineData(HideoutBuildingEnum.PurpleMine, InventoryItemEnum.PurpleOre)]
    [InlineData(HideoutBuildingEnum.WhiteMine, InventoryItemEnum.WhiteOre)]
    [InlineData(HideoutBuildingEnum.CopperMine, InventoryItemEnum.CopperOre)]
    [InlineData(HideoutBuildingEnum.BlackMine, InventoryItemEnum.BlackOre)]
    public void Mine_StartsTwoSlotsAndProducesOnlyItsOwnOre(HideoutBuildingEnum building, InventoryItemEnum ore)
    {
        var constructionEnds = DateTimeOffset.UnixEpoch.AddSeconds(5);
        var mine = FarmState.Start(building, constructionEnds);

        Assert.False(mine.Advance(building, constructionEnds));
        Assert.True(mine.Advance(building, constructionEnds.AddDays(1)));
        Assert.Equal(ore, mine.Slots[0].Ready);
        Assert.Equal(ore, mine.Slots[1].Ready);
        Assert.Equal(InventoryItemEnum.None, mine.Slots[2].Ready);
        Assert.False(mine.Advance(building, constructionEnds.AddDays(2)));
    }
}
