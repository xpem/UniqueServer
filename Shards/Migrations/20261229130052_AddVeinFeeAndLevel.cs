using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddVeinFeeAndLevel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 300 = Shards:Balance:Veins:Capacity: os veios que já existem têm o tamanho inicial e seguem no mesmo ritmo
            migrationBuilder.AddColumn<int>(
                name: "Capacity",
                table: "MineVein",
                type: "integer",
                nullable: false,
                defaultValue: 300);

            migrationBuilder.AddColumn<string>(
                name: "FeeOres",
                table: "MineVein",
                type: "text",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<int>(
                name: "FeePercent",
                table: "MineVein",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "FeeProgress",
                table: "MineVein",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Level",
                table: "MineVein",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "OccupantFee",
                table: "MineVein",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Capacity",
                table: "MineVein");

            migrationBuilder.DropColumn(
                name: "FeeOres",
                table: "MineVein");

            migrationBuilder.DropColumn(
                name: "FeePercent",
                table: "MineVein");

            migrationBuilder.DropColumn(
                name: "FeeProgress",
                table: "MineVein");

            migrationBuilder.DropColumn(
                name: "Level",
                table: "MineVein");

            migrationBuilder.DropColumn(
                name: "OccupantFee",
                table: "MineVein");
        }
    }
}
