using BaseModels;
using BaseModels.Configs;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;
using UserManagementService.Model.Response;
using UserManagementService.Repo;
using UserManagementService.Service;

namespace UserManagementRepoTests
{
    /// <summary>
    /// Sessões de refresh token por dispositivo: fluxo completo de UserService (login, refresh, troca de senha)
    /// com os repositórios reais sobre um SQLite em memória e um relógio controlado.
    /// </summary>
    [TestClass]
    public class UserSessionTests
    {
        const string Email = "sessao_teste@email.com";
        const string Password = "121212";
        const string InvalidMessage = "Invalid or expired refresh token";

        SqliteConnection connection = null!;
        IDbContextFactory<UserManagementDbCtx> dbFactory = null!;
        ManualTimeProvider clock = null!;
        UserService userService = null!;
        int userId;

        [TestInitialize]
        public async Task Setup()
        {
            connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();

            dbFactory = new TestDbCtxFactory(new DbContextOptionsBuilder<UserManagementDbCtx>().UseSqlite(connection).Options);

            await using (var db = await dbFactory.CreateDbContextAsync())
                await db.Database.EnsureCreatedAsync();

            clock = new ManualTimeProvider(DateTimeOffset.UtcNow);

            PasswordHashService passwordHashService = new();
            UserRepo userRepo = new(dbFactory);

            User user = new()
            {
                Name = "sessao",
                Email = Email,
                Password = passwordHashService.Hash(Password),
                PasswordAlgo = PasswordAlgo.Pbkdf2,
                CreatedAt = DateTime.UtcNow,
                IsGoogleAuth = false,
            };
            await userRepo.CreateAsync(user);
            userId = user.Id;

            userService = new UserService(userRepo, new UserHistoricRepo(dbFactory),
                new Mock<ISendRecoverPasswordEmailService>().Object, new Mock<IEncryptionService>().Object,
                new JwtTokenService("iezfxheYc3rduxaqQ+OXQNkbp0MAfZs4jU/8nU+c3isVuvcOdFPV1TzLDIy9X6oe"),
                new GoogleAuthKeys("test-client-id", "secret", "url"), passwordHashService,
                new UserSessionService(new UserSessionRepo(dbFactory), clock));
        }

        [TestCleanup]
        public async Task Cleanup() => await connection.DisposeAsync();

        async Task<ResToken> LoginAsync(string? source = null)
        {
            BaseResp resp = await userService.GenerateTokenAsync(new ReqUserSession { Email = Email, Password = Password, Source = source });
            Assert.IsTrue(resp.Success, resp.Error?.Message);
            ResToken token = (ResToken)resp.Content!;
            Assert.IsFalse(string.IsNullOrEmpty(token.Token));
            Assert.IsFalse(string.IsNullOrEmpty(token.RefreshToken));
            return token;
        }

        Task<BaseResp> RefreshAsync(string refreshToken) =>
            userService.RefreshTokenAsync(new ReqRefreshToken { RefreshToken = refreshToken });

        async Task<string> RefreshOkAsync(string refreshToken)
        {
            BaseResp resp = await RefreshAsync(refreshToken);
            Assert.IsTrue(resp.Success, resp.Error?.Message);
            ResToken token = (ResToken)resp.Content!;
            Assert.IsFalse(string.IsNullOrEmpty(token.Token));
            Assert.IsFalse(string.IsNullOrEmpty(token.RefreshToken));
            Assert.AreNotEqual(refreshToken, token.RefreshToken, "o refresh deve rotacionar o token");
            return token.RefreshToken!;
        }

        static void AssertInvalid(BaseResp resp)
        {
            Assert.IsFalse(resp.Success);
            Assert.AreEqual(ErrorCode.InvalidUserPasswordLogin, resp.ErrorCode);
            Assert.AreEqual(InvalidMessage, resp.Error?.Message);
            Assert.IsNull(resp.Content);
        }

        async Task<List<UserSession>> SessionsAsync()
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            return await db.UserSession.AsNoTracking().Where(x => x.UserId == userId).OrderBy(x => x.Id).ToListAsync();
        }

        [TestMethod]
        public async Task TwoLogins_CreateTwoSessionsValidInParallel()
        {
            ResToken deviceA = await LoginAsync("xpemfinancial");
            ResToken deviceB = await LoginAsync("bookshelf");

            Assert.AreNotEqual(deviceA.RefreshToken, deviceB.RefreshToken);
            Assert.HasCount(2, await SessionsAsync());

            // o login de B não invalidou A, e ambos renovam
            await RefreshOkAsync(deviceA.RefreshToken!);
            await RefreshOkAsync(deviceB.RefreshToken!);
        }

        [TestMethod]
        public async Task Refresh_OfOneSession_DoesNotAffectTheOther()
        {
            ResToken deviceA = await LoginAsync();
            ResToken deviceB = await LoginAsync();

            string a1 = await RefreshOkAsync(deviceA.RefreshToken!);
            clock.Advance(TimeSpan.FromMinutes(5));
            string a2 = await RefreshOkAsync(a1);
            clock.Advance(TimeSpan.FromMinutes(5));

            List<UserSession> before = await SessionsAsync();
            UserSession sessionB = before.Single(x => x.RefreshTokenHash == UserSessionService.HashToken(deviceB.RefreshToken!));
            Assert.IsNull(sessionB.PreviousRefreshTokenHash, "a sessão B não pode ter sido rotacionada");

            // B continua com o token do login, mesmo depois das rotações de A
            string b1 = await RefreshOkAsync(deviceB.RefreshToken!);
            await RefreshOkAsync(a2);
            await RefreshOkAsync(b1);
        }

        [TestMethod]
        public async Task OldToken_AcceptedOnlyWithinGraceWindow()
        {
            ResToken login = await LoginAsync();
            string original = login.RefreshToken!;

            // a resposta deste refresh "se perde": o cliente não recebe 'lost'
            string lost = await RefreshOkAsync(original);

            // retentativa com o token antigo dentro da janela de graça: aceita
            clock.Advance(TimeSpan.FromSeconds(30));
            string retried = await RefreshOkAsync(original);
            Assert.AreNotEqual(lost, retried);

            // a sessão segue com um único token atual (o da retentativa)
            Assert.HasCount(1, await SessionsAsync());
            AssertInvalid(await RefreshAsync(lost));

            // fora da janela (contada a partir da primeira rotação), o antigo é recusado
            clock.Advance(TimeSpan.FromSeconds(31));
            AssertInvalid(await RefreshAsync(original));

            // e o token atual continua funcionando
            await RefreshOkAsync(retried);
        }

        [TestMethod]
        public async Task PreviousToken_RejectedAfterGraceWindow()
        {
            ResToken login = await LoginAsync();
            string current = await RefreshOkAsync(login.RefreshToken!);

            clock.Advance(UserSessionService.PreviousTokenGracePeriod + TimeSpan.FromSeconds(1));

            AssertInvalid(await RefreshAsync(login.RefreshToken!));
            await RefreshOkAsync(current);
        }

        [TestMethod]
        public async Task ExpiredToken_RejectedWithCurrentMessage()
        {
            ResToken login = await LoginAsync();

            clock.Advance(UserSessionService.SessionLifetime + TimeSpan.FromMinutes(1));

            AssertInvalid(await RefreshAsync(login.RefreshToken!));
        }

        [TestMethod]
        public async Task Refresh_ExtendsSessionExpiry()
        {
            ResToken login = await LoginAsync();

            clock.Advance(TimeSpan.FromDays(80));
            string renewed = await RefreshOkAsync(login.RefreshToken!);

            // 80 + 80 dias > 90 do login original, mas a rotação renovou a sessão por mais 90
            clock.Advance(TimeSpan.FromDays(80));
            await RefreshOkAsync(renewed);
        }

        [TestMethod]
        public async Task UnknownToken_RejectedWithCurrentMessage()
        {
            await LoginAsync();
            AssertInvalid(await RefreshAsync("nao-existe"));
        }

        [TestMethod]
        public async Task PasswordChange_RevokesAllSessions()
        {
            ResToken deviceA = await LoginAsync();
            ResToken deviceB = await LoginAsync();
            string a1 = await RefreshOkAsync(deviceA.RefreshToken!);

            BaseResp changed = await userService.UpdatePasswordAsync(new ReqRecoverPassword { Password = "novaSenha", PasswordConfirmation = "novaSenha" }, userId);
            Assert.IsTrue(changed.Success);

            AssertInvalid(await RefreshAsync(a1));
            AssertInvalid(await RefreshAsync(deviceA.RefreshToken!)); // mesmo dentro da janela de graça
            AssertInvalid(await RefreshAsync(deviceB.RefreshToken!));
        }

        [TestMethod]
        public async Task Login_CleansUpExpiredAndRevokedSessions()
        {
            await LoginAsync();
            await LoginAsync();
            await userService.UpdatePasswordAsync(new ReqRecoverPassword { Password = "novaSenha", PasswordConfirmation = "novaSenha" }, userId);

            BaseResp resp = await userService.GenerateTokenAsync(new ReqUserSession { Email = Email, Password = "novaSenha" });
            Assert.IsTrue(resp.Success);

            List<UserSession> sessions = await SessionsAsync();
            Assert.HasCount(1, sessions);
            Assert.IsNull(sessions[0].RevokedAt);
        }

        [TestMethod]
        public async Task Token_IsStoredOnlyAsSha256Hash()
        {
            ResToken login = await LoginAsync("xpemfinancial");

            UserSession session = (await SessionsAsync()).Single();
            Assert.AreNotEqual(login.RefreshToken, session.RefreshTokenHash);
            Assert.AreEqual(UserSessionService.HashToken(login.RefreshToken!), session.RefreshTokenHash);
            Assert.AreEqual(64, session.RefreshTokenHash.Length);
            Assert.AreEqual("xpemfinancial", session.ClientInfo);

            await using var db = await dbFactory.CreateDbContextAsync();
            User user = await db.User.AsNoTracking().SingleAsync(x => x.Id == userId);
            Assert.IsNull(user.RefreshToken, "a coluna antiga de User não é mais usada");
        }

        [TestMethod]
        public void HashToken_MatchesPostgresSha256HexFormat()
        {
            // a migração calcula encode(sha256(convert_to(token,'UTF8')),'hex'): hex minúsculo do SHA-256 em UTF-8.
            // vetor oficial do SHA-256 para "abc":
            Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", UserSessionService.HashToken("abc"));
        }

        sealed class TestDbCtxFactory(DbContextOptions<UserManagementDbCtx> options) : IDbContextFactory<UserManagementDbCtx>
        {
            public UserManagementDbCtx CreateDbContext() => new(options);
        }
    }

    public sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        DateTimeOffset now = start;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan by) => now = now.Add(by);
    }
}
