using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectX.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProfessionTools : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FishingToolType",
                table: "Characters",
                type: "int",
                nullable: false,
                defaultValue: 1027);

            migrationBuilder.AddColumn<int>(
                name: "HerbalismToolType",
                table: "Characters",
                type: "int",
                nullable: false,
                defaultValue: 1028);

            migrationBuilder.AddColumn<int>(
                name: "LumberjackToolType",
                table: "Characters",
                type: "int",
                nullable: false,
                defaultValue: 1029);

            migrationBuilder.AddColumn<int>(
                name: "MiningToolType",
                table: "Characters",
                type: "int",
                nullable: false,
                defaultValue: 1030);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FishingToolType",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "HerbalismToolType",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "LumberjackToolType",
                table: "Characters");

            migrationBuilder.DropColumn(
                name: "MiningToolType",
                table: "Characters");
        }
    }
}
