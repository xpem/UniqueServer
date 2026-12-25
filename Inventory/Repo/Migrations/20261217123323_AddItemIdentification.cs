using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Inventory.Repo.Migrations
{
    /// <inheritdoc />
    public partial class AddItemIdentification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ItemIdentification",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    PhotoName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Model = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ResponseJson = table.Column<string>(type: "text", nullable: true),
                    StopReason = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    InputTokens = table.Column<long>(type: "bigint", nullable: false),
                    OutputTokens = table.Column<long>(type: "bigint", nullable: false),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ItemId = table.Column<int>(type: "integer", nullable: true),
                    FinalName = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    FinalTechnicalDescription = table.Column<string>(type: "character varying(350)", maxLength: 350, nullable: true),
                    FinalCategoryId = table.Column<int>(type: "integer", nullable: true),
                    FinalSubCategoryId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemIdentification", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ItemIdentification_UserId_CreatedAt",
                table: "ItemIdentification",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItemIdentification");
        }
    }
}
