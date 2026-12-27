using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddIncursions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Incursion",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false),
                    Route = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CollectedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<int>(type: "integer", nullable: true),
                    ChambersCleared = table.Column<int>(type: "integer", nullable: false),
                    Quartz = table.Column<int>(type: "integer", nullable: false),
                    XpPerChamber = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Incursion", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Incursion_Player_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Player",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IncursionChamber",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncursionId = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Ore = table.Column<int>(type: "integer", nullable: false),
                    Defense = table.Column<int>(type: "integer", nullable: false),
                    Reward = table.Column<int>(type: "integer", nullable: false),
                    Fuel = table.Column<int>(type: "integer", nullable: false),
                    CounterFuel = table.Column<int>(type: "integer", nullable: false),
                    EndsAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncursionChamber", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncursionChamber_Incursion_IncursionId",
                        column: x => x.IncursionId,
                        principalTable: "Incursion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "IncursionGem",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    IncursionId = table.Column<int>(type: "integer", nullable: false),
                    Chamber = table.Column<int>(type: "integer", nullable: false),
                    Ore = table.Column<int>(type: "integer", nullable: false),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncursionGem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncursionGem_Incursion_IncursionId",
                        column: x => x.IncursionId,
                        principalTable: "Incursion",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Incursion_PlayerId_Active",
                table: "Incursion",
                column: "PlayerId",
                unique: true,
                filter: "\"SentAtUtc\" IS NOT NULL AND \"CollectedAtUtc\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Incursion_PlayerId_WeekStart_Route",
                table: "Incursion",
                columns: new[] { "PlayerId", "WeekStart", "Route" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncursionChamber_IncursionId_Number",
                table: "IncursionChamber",
                columns: new[] { "IncursionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IncursionGem_IncursionId",
                table: "IncursionGem",
                column: "IncursionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncursionChamber");

            migrationBuilder.DropTable(
                name: "IncursionGem");

            migrationBuilder.DropTable(
                name: "Incursion");
        }
    }
}
