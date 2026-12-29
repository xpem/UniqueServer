using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddMineVeins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MineVein",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    MineId = table.Column<int>(type: "integer", nullable: false),
                    Remaining = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OccupantId = table.Column<int>(type: "integer", nullable: true),
                    OccupantOre = table.Column<int>(type: "integer", nullable: true),
                    OccupiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastMinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MineVein", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MineVein_Mine_MineId",
                        column: x => x.MineId,
                        principalTable: "Mine",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MineVein_Player_OccupantId",
                        column: x => x.OccupantId,
                        principalTable: "Player",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MineVein_MineId",
                table: "MineVein",
                column: "MineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MineVein_OccupantId",
                table: "MineVein",
                column: "OccupantId",
                unique: true);

            // toda mina que já existe ganha um veio cheio (300 = Shards:Balance:Veins:Capacity)
            migrationBuilder.Sql("""
                INSERT INTO "MineVein" ("MineId", "Remaining", "UpdatedAtUtc")
                SELECT "Id", 300, now() FROM "Mine";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MineVein");
        }
    }
}
