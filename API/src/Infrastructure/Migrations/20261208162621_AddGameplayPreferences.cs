using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectX.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGameplayPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GameplayPreferences",
                table: "CharacterSettings",
                type: "nvarchar(1024)",
                maxLength: 1024,
                nullable: false,
                defaultValueSql: "N'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GameplayPreferences",
                table: "CharacterSettings");
        }
    }
}
