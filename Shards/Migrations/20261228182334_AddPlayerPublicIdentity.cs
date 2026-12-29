using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shards.Migrations
{
    /// <inheritdoc />
    public partial class AddPlayerPublicIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsBot",
                table: "Player",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Nickname",
                table: "Player",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NicknameKey",
                table: "Player",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            // um código por linha: os jogadores atuais precisam de valores diferentes para o índice único
            migrationBuilder.AddColumn<Guid>(
                name: "PublicId",
                table: "Player",
                type: "uuid",
                nullable: false,
                defaultValueSql: "gen_random_uuid()");

            migrationBuilder.CreateIndex(
                name: "IX_Player_NicknameKey",
                table: "Player",
                column: "NicknameKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Player_PublicId",
                table: "Player",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Incursion_EndsAtUtc",
                table: "Incursion",
                column: "EndsAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Player_NicknameKey",
                table: "Player");

            migrationBuilder.DropIndex(
                name: "IX_Player_PublicId",
                table: "Player");

            migrationBuilder.DropIndex(
                name: "IX_Incursion_EndsAtUtc",
                table: "Incursion");

            migrationBuilder.DropColumn(
                name: "IsBot",
                table: "Player");

            migrationBuilder.DropColumn(
                name: "Nickname",
                table: "Player");

            migrationBuilder.DropColumn(
                name: "NicknameKey",
                table: "Player");

            migrationBuilder.DropColumn(
                name: "PublicId",
                table: "Player");
        }
    }
}
