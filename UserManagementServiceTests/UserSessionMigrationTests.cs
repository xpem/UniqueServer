using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UserManagementService.Model;
using UserManagementService.Repo;
using UserManagementService.Service;

namespace UserManagementRepoTests
{
    /// <summary>
    /// Aplica as migrações reais num PostgreSQL DESCARTÁVEL e confere que o refresh token salvo em
    /// User.RefreshToken antes da migração AddUserSessions continua aceito depois dela.
    /// Só roda se a variável de ambiente USERSESSION_TEST_PG tiver a connection string de um banco de
    /// teste (o banco é APAGADO e recriado). Ex.: um container "docker run -e POSTGRES_PASSWORD=... -p 55432:5432 postgres:16".
    /// </summary>
    [TestClass]
    public class UserSessionMigrationTests
    {
        const string EnvVar = "USERSESSION_TEST_PG";

        [TestMethod]
        public async Task Migration_PreservesExistingRefreshToken()
        {
            string? conn = Environment.GetEnvironmentVariable(EnvVar);
            if (string.IsNullOrWhiteSpace(conn))
            {
                Assert.Inconclusive($"Defina {EnvVar} com a connection string de um PostgreSQL de teste para rodar este teste.");
                return;
            }

            DbContextOptions<UserManagementDbCtx> options = new DbContextOptionsBuilder<UserManagementDbCtx>().UseNpgsql(conn).Options;
            PgFactory factory = new(options);

            const string legacyToken = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            DateTime legacyExpiry = DateTime.UtcNow.AddDays(42);
            legacyExpiry = legacyExpiry.AddTicks(-(legacyExpiry.Ticks % 10)); // precisão de microssegundos do PostgreSQL

            await using (var db = factory.CreateDbContext())
            {
                await db.Database.EnsureDeletedAsync();

                // estado de produção ANTES da implantação: até a migração anterior
                await db.GetService<IMigrator>().MigrateAsync("20261001222313_AddPasswordAlgoToUser");

                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "User" ("Name", "Email", "Password", "PasswordAlgo", "IsGoogleAuth", "CreatedAt", "RefreshToken", "RefreshTokenExpiry")
                    VALUES ('legado', 'legado@email.com', NULL, 0, TRUE, now(), {legacyToken}, {legacyExpiry}),
                           ('sem-token', 'semtoken@email.com', NULL, 0, TRUE, now(), NULL, NULL)
                    """);

                // implantação
                await db.Database.MigrateAsync();
            }

            await using (var db = factory.CreateDbContext())
            {
                List<UserSession> sessions = await db.UserSession.AsNoTracking().ToListAsync();
                Assert.HasCount(1, sessions, "só o usuário com refresh token vira sessão");

                UserSession migrated = sessions[0];
                Assert.AreEqual(UserSessionService.HashToken(legacyToken), migrated.RefreshTokenHash);
                Assert.AreEqual(legacyExpiry, migrated.ExpiresAt.ToUniversalTime());
                Assert.AreEqual("migrated", migrated.ClientInfo);
                Assert.IsNull(migrated.RevokedAt);
            }

            // o app que tinha o token antigo consegue renovar normalmente
            UserSessionService sessionService = new(new UserSessionRepo(factory), TimeProvider.System);
            UserSessionRotation? rotation = await sessionService.RotateAsync(legacyToken);

            Assert.IsNotNull(rotation);
            Assert.AreNotEqual(legacyToken, rotation.RefreshToken);
            Assert.IsNotNull(await sessionService.RotateAsync(rotation.RefreshToken));

            await using (var db = factory.CreateDbContext())
                await db.Database.EnsureDeletedAsync();
        }

        sealed class PgFactory(DbContextOptions<UserManagementDbCtx> options) : IDbContextFactory<UserManagementDbCtx>
        {
            public UserManagementDbCtx CreateDbContext() => new(options);
        }
    }
}
