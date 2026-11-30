using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectX.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGatheringPotions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DECLARE @Catalog TABLE (ItemId int, RecipeId smallint, Name nvarchar(32));
                INSERT INTO @Catalog (ItemId, RecipeId, Name)
                VALUES (515, 22, N'FishingPotion'),
                       (516, 23, N'HerbalismPotion'),
                       (517, 24, N'LumberjackPotion'),
                       (518, 25, N'MiningPotion');

                DECLARE @ModDate datetimeoffset = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00');

                INSERT INTO InventoryItems (Id, Name, MaxCount, ModDate)
                SELECT ItemId, Name, 255, @ModDate
                FROM @Catalog c
                WHERE NOT EXISTS (SELECT 1 FROM InventoryItems i WHERE i.Id = c.ItemId);

                INSERT INTO CraftingRecipes (Id, Type, Name, Requirement, Reward, Status, ModDate)
                SELECT RecipeId, 1, Name, N'{"items":[{"type":500,"count":2}],"level":1}',
                       CONCAT(N'{"item":{"type":', ItemId, N',"count":1},"experience":1000}'),
                       1, @ModDate
                FROM @Catalog c
                WHERE NOT EXISTS (SELECT 1 FROM CraftingRecipes r WHERE r.Id = c.RecipeId);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM CraftingRecipes WHERE Id IN (22, 23, 24, 25);
                DELETE FROM InventoryItems WHERE Id IN (515, 516, 517, 518);
                """);
        }
    }
}
