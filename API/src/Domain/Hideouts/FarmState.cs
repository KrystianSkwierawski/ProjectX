using ProjectX.Domain.Enums;
using ProjectX.Domain.Inventory;

namespace ProjectX.Domain.Hideouts;

// Also stores forestry and mine slots. The original farm JSON shape remains readable.
public sealed class FarmState : UpgradeableHideoutState
{
    public const int InitialRespawnSeconds = 5;

    public FarmSlot[] Slots { get; set; } = Enumerable.Range(0, 6)
        .Select(_ => new FarmSlot())
        .ToArray();

    public int Capacity => Level * 2;

    public static FarmState Start(HideoutBuildingEnum building, DateTimeOffset buildEndsAt)
    {
        var state = new FarmState();

        if (building.HarvestItem() != InventoryItemEnum.None)
        {
            state.StartSlots(0, buildEndsAt);
        }

        return state;
    }

    public bool Advance(HideoutBuildingEnum building, DateTimeOffset now)
    {
        var oldCapacity = Capacity;
        var upgradeDeadline = UpgradeEndsAt;
        var changed = CompleteUpgrade(now);
        var harvestItem = building.HarvestItem();

        if (changed && harvestItem != InventoryItemEnum.None && upgradeDeadline is { } deadline)
        {
            StartSlots(oldCapacity, deadline);
        }

        foreach (var slot in Slots
            .Take(Capacity)
            .Where(x => x.Ready == InventoryItemEnum.None && x.ReadyAt <= now)
            .Where(x => harvestItem != InventoryItemEnum.None || !x.Seeds.IsEmpty))
        {
            if (harvestItem == InventoryItemEnum.None)
            {
                slot.Ready = Product(building, slot.Seeds.Type);
                slot.Seeds.Remove(1);
            }
            else
            {
                slot.Ready = harvestItem;
            }

            slot.ReadyAt = null;
            changed = true;
        }

        return changed;
    }

    private void StartSlots(int startIndex, DateTimeOffset openedAt)
    {
        var readyAt = openedAt.AddSeconds(InitialRespawnSeconds);

        foreach (var slot in Slots
            .Take(Capacity)
            .Skip(startIndex))
        {
            slot.ReadyAt = readyAt;
        }
    }

    public static InventoryItemEnum Product(HideoutBuildingEnum building, InventoryItemEnum seed) => (building, seed) switch
    {
        (HideoutBuildingEnum.Farm, InventoryItemEnum.ChamomileSeed) => InventoryItemEnum.Chamomile,
        (HideoutBuildingEnum.Farm, InventoryItemEnum.StrawberrySeed) => InventoryItemEnum.Strawberry,
        (HideoutBuildingEnum.Farm, InventoryItemEnum.MintSeed) => InventoryItemEnum.Mint,
        (HideoutBuildingEnum.Farm, InventoryItemEnum.LavenderSeed) => InventoryItemEnum.Lavender,
        (HideoutBuildingEnum.Farm, InventoryItemEnum.CalendulaSeed) => InventoryItemEnum.Calendula,
        (HideoutBuildingEnum.Farm, InventoryItemEnum.RaspberrySeed) => InventoryItemEnum.Raspberry,
        (HideoutBuildingEnum.Forestry, InventoryItemEnum.OakSeed) => InventoryItemEnum.OakWood,
        (HideoutBuildingEnum.Forestry, InventoryItemEnum.BirchSeed) => InventoryItemEnum.BirchWood,
        (HideoutBuildingEnum.Forestry, InventoryItemEnum.PineSeed) => InventoryItemEnum.PineWood,
        _ => InventoryItemEnum.None
    };

    public string Apply(HideoutBuildingEnum building, HideoutOperationEnum operation, int slotIndex, int inventorySlot,
        InventoryItemEnum item, int count, double respawnInterval, InventoryState inventory, int capacity, DateTimeOffset now)
    {
        var selfReplenishing = building.HarvestItem() != InventoryItemEnum.None;

        if (slotIndex < 0 || slotIndex >= Capacity || selfReplenishing && operation != HideoutOperationEnum.Harvest)
        {
            return "Unavailable";
        }

        var slot = Slots[slotIndex];

        if (operation == HideoutOperationEnum.Deposit)
        {
            if (inventorySlot < 0 || inventorySlot >= inventory.Items.Count
                || Product(building, item) == InventoryItemEnum.None)
            {
                return "Unavailable";
            }

            var source = inventory.Items[inventorySlot];

            if (source.Type != item || source.Count != count)
            {
                return "StaleState";
            }

            if (!slot.Seeds.IsEmpty && slot.Seeds.Type != source.Type
                || slot.Seeds.Count + source.Count > InventorySlot.MaxStackSize)
            {
                return "InventoryFull";
            }

            slot.Seeds = new InventorySlot(source.Type, slot.Seeds.Count + source.Count);
            source.Remove(source.Count);

            if (slot.Ready == InventoryItemEnum.None && !slot.ReadyAt.HasValue)
            {
                slot.ReadyAt = now.AddSeconds(respawnInterval);
            }
        }
        else if (operation == HideoutOperationEnum.Withdraw)
        {
            if (slot.Seeds.IsEmpty)
            {
                return "Unavailable";
            }

            if (!inventory.Add(slot.Seeds.Type, slot.Seeds.Count, capacity))
            {
                return "InventoryFull";
            }

            slot.Seeds = InventorySlot.Empty();
            slot.ReadyAt = null;
        }
        else if (operation == HideoutOperationEnum.Harvest)
        {
            if (slot.Ready == InventoryItemEnum.None)
            {
                return "Unavailable";
            }

            if (!inventory.Add(slot.Ready, 1, capacity))
            {
                return "InventoryFull";
            }

            slot.Ready = InventoryItemEnum.None;
            slot.ReadyAt = selfReplenishing || !slot.Seeds.IsEmpty ? now.AddSeconds(respawnInterval) : null;
        }
        else
        {
            return "Unavailable";
        }

        return "Applied";
    }
}

public sealed class FarmSlot
{
    public InventorySlot Seeds { get; set; } = InventorySlot.Empty();

    public InventoryItemEnum Ready { get; set; }

    public DateTimeOffset? ReadyAt { get; set; }
}
