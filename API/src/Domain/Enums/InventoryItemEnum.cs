namespace ProjectX.Domain.Enums;

public enum InventoryItemEnum
{
    None,

    #region Common

    Can = 100,
    Currency = 101,

    #endregion

    #region Fishing&Cooking

    Fish = 200,
    CookedFish = 201,
    Rice = 202,
    Sushi = 203,

    #endregion

    #region Mining&Blacksmithing

    PurpleOre = 300,
    WhiteOre = 301,
    CopperOre = 302,
    BlackOre = 303,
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
    IronHelmet = 1005,
    IronChest = 1006,
    IronBoots = 1007,
    IronSword = 1008,
    AmmoArrow1 = 1009,
    AmmoArrow2 = 1010,
    AmmoArrow3 = 1011,
    AmmoRune1 = 1012,
    AmmoRune2 = 1013,
    AmmoRune3 = 1014,
    AmmoFeather1 = 1015,
    AmmoFeather2 = 1016,
    AmmoFeather3 = 1017,
    AmmoOil1 = 1018,
    AmmoOil2 = 1019,
    AmmoOil3 = 1020,
    IronWand = 1021,
    IronBow = 1022,
    ScoutHelmet = 1023,
    GuardChest = 1024,
    TrailBoots = 1025,
    BalancedSword = 1026,

    FishingToolTemplate = 1027,
    HerbalismToolTemplate = 1028,
    LumberjackToolTemplate = 1029,
    MiningToolTemplate = 1030,
    BasicFishingRod = 1031,
    FineFishingRod = 1032,
    BasicSickle = 1033,
    FineSickle = 1034,
    BasicAxe = 1035,
    FineAxe = 1036,
    BasicPickaxe = 1037,
    FinePickaxe = 1038,

    #endregion
}
