using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ProjectX.Domain.Entities;
using ProjectX.Domain.Enums;

namespace ProjectX.Infrastructure.Persistance.Configurations;

public class CharacterConfiguration : IEntityTypeConfiguration<Character>
{
    public void Configure(EntityTypeBuilder<Character> builder)
    {
        builder.Property(character => character.Name).IsRequired().HasMaxLength(100);

        builder.Property(character => character.FishingToolType)
            .HasDefaultValue(InventoryItemEnum.FishingToolTemplate)
            .HasSentinel(InventoryItemEnum.FishingToolTemplate);

        builder.Property(character => character.HerbalismToolType)
            .HasDefaultValue(InventoryItemEnum.HerbalismToolTemplate)
            .HasSentinel(InventoryItemEnum.HerbalismToolTemplate);

        builder.Property(character => character.LumberjackToolType)
            .HasDefaultValue(InventoryItemEnum.LumberjackToolTemplate)
            .HasSentinel(InventoryItemEnum.LumberjackToolTemplate);

        builder.Property(character => character.MiningToolType)
            .HasDefaultValue(InventoryItemEnum.MiningToolTemplate)
            .HasSentinel(InventoryItemEnum.MiningToolTemplate);

        builder.HasIndex(character => character.Name).IsUnique();

        builder
            .HasOne(character => character.CharacterInventory)
            .WithOne(inventory => inventory.Character)
            .HasForeignKey<CharacterInventory>(inventory => inventory.Id);

        builder
            .HasMany(character => character.CharacterTransforms)
            .WithOne(transform => transform.Character)
            .HasForeignKey(transform => transform.CharacterId);

        builder
            .HasMany(character => character.CharacterExperiences)
            .WithOne(experience => experience.Character)
            .HasForeignKey(experience => experience.CharacterId);

        builder
            .HasMany(character => character.CharacterQuests)
            .WithOne(characterQuest => characterQuest.Character)
            .HasForeignKey(characterQuest => characterQuest.CharacterId);
    }
}
