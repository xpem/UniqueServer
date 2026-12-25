using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddCollectionCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CollectionCard",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlayerId = table.Column<int>(type: "integer", nullable: false),
                    OreType = table.Column<int>(type: "integer", nullable: false),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    ObtainedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SeenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClaimedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CollectionCard", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CollectionCard_Player_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Player",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CollectionCard_PlayerId_OreType_Stage",
                table: "CollectionCard",
                columns: new[] { "PlayerId", "OreType", "Stage" },
                unique: true);

            // quem já joga entra com o que obteve: a linha do inventário existe mesmo com saldo 0. A data é desconhecida (nula) e
            // a carta já conta como vista, para o jogo não avisar tudo de uma vez. OreType 1 é o quartzo, a moeda, que não tem carta.
            migrationBuilder.Sql("""
                INSERT INTO "CollectionCard" ("PlayerId", "OreType", "Stage", "ObtainedAtUtc", "SeenAtUtc", "ClaimedAtUtc")
                SELECT "PlayerId", "OreType", "Stage", NULL, now(), NULL
                FROM "InventoryItem"
                WHERE "OreType" <> 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CollectionCard");
        }
    }
}
