using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddDepositOre : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // o minério do depósito (a raridade define a defesa). As linhas antigas rendiam ametista (OreType.Amethyst = 7),
            // então o default preserva o comportamento dos depósitos já atacados.
            migrationBuilder.AddColumn<int>(
                name: "Ore",
                table: "Deposit",
                type: "integer",
                nullable: false,
                defaultValue: 7);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Ore",
                table: "Deposit");
        }
    }
}
