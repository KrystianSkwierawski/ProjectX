using System;

namespace Assets.Scripts.Areas.Shared.Attributes
{
    [AttributeUsage(AttributeTargets.Field, AllowMultiple = false)]
    public class InventoryItemParametersAttribute : Attribute
    {
        public int MaxHealth { get; set; }

        public short Strength { get; set; }

        public short Dexterity { get; set; }

        public short Speed { get; set; }

        public short Intellect { get; set; }

        public short Armor { get; set; }

        public short Fishing { get; set; }

        public short Herbalism { get; set; }

        public short Lumberjack { get; set; }

        public short Mining { get; set; }

        public WeaponCategoryEnum WeaponCategory { get; set; }
    }
}
