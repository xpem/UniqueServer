using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace UserManagementService.Repo.Migrations
{
    /// <inheritdoc />
    public partial class AddUserSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "UserSession",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<int>(type: "integer", nullable: false),
                    RefreshTokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastUsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClientInfo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PreviousRefreshTokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PreviousValidUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSession", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserSession_User_UserId",
                        column: x => x.UserId,
                        principalTable: "User",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserSession_PreviousRefreshTokenHash",
                table: "UserSession",
                column: "PreviousRefreshTokenHash");

            migrationBuilder.CreateIndex(
                name: "IX_UserSession_RefreshTokenHash",
                table: "UserSession",
                column: "RefreshTokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSession_UserId",
                table: "UserSession",
                column: "UserId");

            // Converte o refresh token único de cada usuário em uma sessão, para ninguém ser deslogado
            // na implantação. O hash é o mesmo de UserSessionService.HashToken: SHA-256 do texto em
            // UTF-8, em hex minúsculo (sha256() é nativo do PostgreSQL 11+).
            // As colunas User.RefreshToken/RefreshTokenExpiry ficam SEM USO, mas não são removidas
            // nesta etapa (permitem voltar para a versão anterior do servidor).
            migrationBuilder.Sql("""
                INSERT INTO "UserSession" ("UserId", "RefreshTokenHash", "ExpiresAt", "CreatedAt", "LastUsedAt", "ClientInfo")
                SELECT u."Id",
                       encode(sha256(convert_to(u."RefreshToken", 'UTF8')), 'hex'),
                       u."RefreshTokenExpiry",
                       now(),
                       now(),
                       'migrated'
                FROM "User" u
                WHERE u."RefreshToken" IS NOT NULL
                  AND u."RefreshToken" <> ''
                  AND u."RefreshTokenExpiry" IS NOT NULL
                ON CONFLICT ("RefreshTokenHash") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserSession");
        }
    }
}
