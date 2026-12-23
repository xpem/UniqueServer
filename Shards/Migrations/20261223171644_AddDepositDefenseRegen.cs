using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddDepositDefenseRegen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DefenseRegenFromUtc",
                table: "Deposit",
                type: "timestamp with time zone",
                nullable: true);

            // depósitos abertos já derrubados: a contagem começa agora, então ganham a carência inteira
            migrationBuilder.Sql("UPDATE \"Deposit\" SET \"DefenseRegenFromUtc\" = now() WHERE \"Status\" = 1 AND \"DefenseCurrent\" = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefenseRegenFromUtc",
                table: "Deposit");
        }
    }
}
