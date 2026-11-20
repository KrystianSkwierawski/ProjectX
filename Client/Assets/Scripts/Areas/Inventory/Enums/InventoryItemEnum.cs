using System;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Areas.Shared.Attributes;

namespace Assets.Scripts.Areas.Inventory.Enums
{
    public enum InventoryItemEnum
    {
        None,

        #region Common

        Can = 100,
        Currency = 101,
        Xp = 102,

        #endregion

        #region Fishing&Cooking

        Fish = 200,
        CookedFish = 201,
        Rice = 202,

        [ItemRarity(ItemRarityEnum.Uncommon)]
        Sushi = 203,

        #endregion

        #region Mining&Blacksmithing

        PurpleOre = 300,
        WhiteOre = 301,
        CopperOre = 302,
        BlackOre = 303,

        [ItemRarity(ItemRarityEnum.Rare)]
        PurpleBar = 304,

        WhiteBar = 305,
        CopperBar = 306,
        BlackBar = 307,

        #endregion

        #region Lumberjack

        Wood = 400,
        OakWood = 401,
        OakSeed = 402,
        BirchWood = 403,
        BirchSeed = 404,
        PineWood = 405,
        PineSeed = 406,

        #endregion

        #region Herbalism&Alchemy

        Chamomile = 500,
        HealthPotion = 501,

        [ItemRarity(ItemRarityEnum.Uncommon)]
        StrengthPotion = 502,

        SpeedPotion = 503,
        ChamomileSeed = 504,
        Strawberry = 505,
        StrawberrySeed = 506,
        Mint = 507,
        MintSeed = 508,
        Lavender = 509,
        LavenderSeed = 510,
        Calendula = 511,
        CalendulaSeed = 512,
        Raspberry = 513,
        RaspberrySeed = 514,
        FishingPotion = 515,
        HerbalismPotion = 516,
        LumberjackPotion = 517,
        MiningPotion = 518,

        #endregion

        #region Gear

        HelmetTemplate = 1000,
        ChestTemplate = 1001,
        BootsTemplate = 1002,
        WeaponTemplate = 1003,
        AmmoTemplate = 1004,

        [InventoryItemParameters(MaxHealth = 10, Armor = 10)]
        IronHelmet = 1005,

        [InventoryItemParameters(MaxHealth = 20, Armor = 20)]
        IronChest = 1006,

        [InventoryItemParameters(MaxHealth = 5, Speed = 80, Armor = 5)]
        IronBoots = 1007,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Strength = 20)]
        [ItemRarity(ItemRarityEnum.Legendary)]
        IronSword = 1008,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Bow, Dexterity = 5)]
        AmmoArrow1 = 1009,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Bow, Dexterity = 10)]
        AmmoArrow2 = 1010,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Bow, Dexterity = 15)]
        [ItemRarity(ItemRarityEnum.Rare)]
        AmmoArrow3 = 1011,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Wand, Intellect = 5)]
        AmmoRune1 = 1012,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Wand, Intellect = 10)]
        AmmoRune2 = 1013,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Wand, Intellect = 15)]
        AmmoRune3 = 1014,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Armor = 5)]
        AmmoFeather1 = 1015,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Armor = 10)]
        AmmoFeather2 = 1016,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Armor = 15)]
        AmmoFeather3 = 1017,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Strength = 5)]
        AmmoOil1 = 1018,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Strength = 10)]
        AmmoOil2 = 1019,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Strength = 15)]
        AmmoOil3 = 1020,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Wand, Intellect = 20)]
        [ItemRarity(ItemRarityEnum.Epic)]
        IronWand = 1021,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Bow, Dexterity = 20)]
        IronBow = 1022,

        [InventoryItemParameters(MaxHealth = 6, Armor = 4, Dexterity = 8)]
        [ItemRarity(ItemRarityEnum.Uncommon)]
        ScoutHelmet = 1023,

        [InventoryItemParameters(MaxHealth = 12, Armor = 32)]
        [ItemRarity(ItemRarityEnum.Rare)]
        GuardChest = 1024,

        [InventoryItemParameters(MaxHealth = 8, Speed = 100, Armor = 2)]
        [ItemRarity(ItemRarityEnum.Uncommon)]
        TrailBoots = 1025,

        [InventoryItemParameters(WeaponCategory = WeaponCategoryEnum.Sword, Strength = 14, Dexterity = 8, Armor = 3)]
        [ItemRarity(ItemRarityEnum.Rare)]
        BalancedSword = 1026,

        FishingToolTemplate = 1027,
        HerbalismToolTemplate = 1028,
        LumberjackToolTemplate = 1029,
        MiningToolTemplate = 1030,

        [InventoryItemParameters(Fishing = 10)]
        BasicFishingRod = 1031,

        [InventoryItemParameters(Fishing = 30)]
        [ItemRarity(ItemRarityEnum.Rare)]
        FineFishingRod = 1032,

        [InventoryItemParameters(Herbalism = 10)]
        BasicSickle = 1033,

        [InventoryItemParameters(Herbalism = 30)]
        [ItemRarity(ItemRarityEnum.Rare)]
        FineSickle = 1034,

        [InventoryItemParameters(Lumberjack = 10)]
        BasicAxe = 1035,

        [InventoryItemParameters(Lumberjack = 30)]
        [ItemRarity(ItemRarityEnum.Rare)]
        FineAxe = 1036,

        [InventoryItemParameters(Mining = 10)]
        BasicPickaxe = 1037,

        [InventoryItemParameters(Mining = 30)]
        [ItemRarity(ItemRarityEnum.Rare)]
        FinePickaxe = 1038,

        #endregion
    }

    public static class InventoryItemEnumExtensions
    {
        public static ItemRarityEnum GetRarity(this InventoryItemEnum value)
        {
            var member = typeof(InventoryItemEnum).GetField(value.ToString());

            return member?.GetCustomAttribute<ItemRarityAttribute>()?.Rarity ?? ItemRarityEnum.Common;
        }

        public static bool IsActionBarItem(this InventoryItemEnum value) => value.IsGear()
            || value is InventoryItemEnum.Currency or InventoryItemEnum.HealthPotion or InventoryItemEnum.StrengthPotion or InventoryItemEnum.SpeedPotion
            || value.IsGatheringPotion();

        public static bool IsGatheringPotion(this InventoryItemEnum value) =>
            value is InventoryItemEnum.FishingPotion or InventoryItemEnum.HerbalismPotion or InventoryItemEnum.LumberjackPotion or InventoryItemEnum.MiningPotion;

        public static InventoryItemParametersAttribute GetInventoryItemParametersAttribute(this InventoryItemEnum value)
        {
            var member = value
                .GetType()
                .GetMember(value.ToString())
                .First();

            return member.GetCustomAttribute<InventoryItemParametersAttribute>();
        }

        public static WeaponCategoryEnum GetWeaponCategory(this InventoryItemEnum value)
        {
            var member = value
                .GetType()
                .GetMember(value.ToString())
                .FirstOrDefault();

            return member?.GetCustomAttribute<InventoryItemParametersAttribute>()?.WeaponCategory ?? WeaponCategoryEnum.None;
        }

        public static bool IsAmmo(this InventoryItemEnum value) => value 
            is InventoryItemEnum.AmmoArrow1
            or InventoryItemEnum.AmmoArrow2
            or InventoryItemEnum.AmmoArrow3
            or InventoryItemEnum.AmmoRune1
            or InventoryItemEnum.AmmoRune2
            or InventoryItemEnum.AmmoRune3
            or InventoryItemEnum.AmmoFeather1
            or InventoryItemEnum.AmmoFeather2
            or InventoryItemEnum.AmmoFeather3
            or InventoryItemEnum.AmmoOil1
            or InventoryItemEnum.AmmoOil2
            or InventoryItemEnum.AmmoOil3;

        public static bool IsWeapon(this InventoryItemEnum value) => value 
            is InventoryItemEnum.IronSword
            or InventoryItemEnum.BalancedSword
            or InventoryItemEnum.IronWand
            or InventoryItemEnum.IronBow;

        public static bool IsArmor(this InventoryItemEnum value) => value 
            is InventoryItemEnum.IronHelmet
            or InventoryItemEnum.ScoutHelmet
            or InventoryItemEnum.GuardChest
            or InventoryItemEnum.TrailBoots
            or InventoryItemEnum.IronChest
            or InventoryItemEnum.IronBoots;

        public static bool IsArmorAmmo(this InventoryItemEnum value) => value 
            is InventoryItemEnum.AmmoFeather1
            or InventoryItemEnum.AmmoFeather2
            or InventoryItemEnum.AmmoFeather3;

        public static bool IsTool(this InventoryItemEnum value) => value
            is InventoryItemEnum.BasicFishingRod or InventoryItemEnum.FineFishingRod
            or InventoryItemEnum.BasicSickle or InventoryItemEnum.FineSickle
            or InventoryItemEnum.BasicAxe or InventoryItemEnum.FineAxe
            or InventoryItemEnum.BasicPickaxe or InventoryItemEnum.FinePickaxe;

        public static bool IsGear(this InventoryItemEnum value) => value.IsWeapon() || value.IsArmor() || value.IsAmmo() || value.IsTool();

        public static int? GetGearScore(this InventoryItemEnum value)
        {
            if (!value.IsGear())
            {
                return null;
            }

            var parameters = value.GetInventoryItemParametersAttribute();

            if (value.IsTool())
            {
                return parameters.Fishing + parameters.Herbalism + parameters.Lumberjack + parameters.Mining;
            }

            // Informational heuristic: movement speed uses a ten-to-one scale against other bonuses.
            var score = parameters.MaxHealth + parameters.Strength + parameters.Dexterity
                + parameters.Intellect + parameters.Armor + parameters.Speed / 10d;

            return (int)Math.Round(score, MidpointRounding.AwayFromZero);
        }

        public static InventoryItemEnum GetGearSlot(this InventoryItemEnum value) => value switch
        {
            InventoryItemEnum.IronHelmet or InventoryItemEnum.ScoutHelmet => InventoryItemEnum.HelmetTemplate,
            InventoryItemEnum.IronChest or InventoryItemEnum.GuardChest => InventoryItemEnum.ChestTemplate,
            InventoryItemEnum.IronBoots or InventoryItemEnum.TrailBoots => InventoryItemEnum.BootsTemplate,
            InventoryItemEnum.BasicFishingRod or InventoryItemEnum.FineFishingRod => InventoryItemEnum.FishingToolTemplate,
            InventoryItemEnum.BasicSickle or InventoryItemEnum.FineSickle => InventoryItemEnum.HerbalismToolTemplate,
            InventoryItemEnum.BasicAxe or InventoryItemEnum.FineAxe => InventoryItemEnum.LumberjackToolTemplate,
            InventoryItemEnum.BasicPickaxe or InventoryItemEnum.FinePickaxe => InventoryItemEnum.MiningToolTemplate,
            _ when value.IsWeapon() => InventoryItemEnum.WeaponTemplate,
            _ when value.IsAmmo() => InventoryItemEnum.AmmoTemplate,
            _ => InventoryItemEnum.None,
        };
    }
}
