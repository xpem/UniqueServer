using BaseModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;
using UserManagementService.Repo;
using UserManagementService.Service;

namespace UserManagementRepoTests
{
    /// <summary>
    /// Pedido de exclusão de dados: pedir, rever, confirmar por email e apagar na hora.
    /// Repositórios reais sobre SQLite em memória, email e removedor simulados e relógio controlado.
    /// </summary>
    [TestClass]
    public class DataDeletionRequestTests
    {
        const string Email = "exclusao_teste@email.com";

        SqliteConnection connection = null!;
        IDbContextFactory<UserManagementDbCtx> dbFactory = null!;
        ManualTimeProvider clock = null!;
        Mock<IDataDeletionEmailService> email = null!;
        Mock<IUserDataRemover> remover = null!;
        DataDeletionRequestService service = null!;
        int userId;

        string? confirmToken;
        int confirmEmails;
        readonly List<string> deleted = [];

        [TestInitialize]
        public async Task Setup()
        {
            connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();

            dbFactory = new Factory(new DbContextOptionsBuilder<UserManagementDbCtx>().UseSqlite(connection).Options);

            await using (var db = await dbFactory.CreateDbContextAsync())
                await db.Database.EnsureCreatedAsync();

            clock = new ManualTimeProvider(DateTimeOffset.UtcNow);

            UserRepo userRepo = new(dbFactory);
            User user = new() { Name = "exclusao", Email = Email, Password = "x", CreatedAt = DateTime.UtcNow, IsGoogleAuth = true };
            await userRepo.CreateAsync(user);
            userId = user.Id;

            confirmToken = null;
            confirmEmails = 0;
            deleted.Clear();

            email = new Mock<IDataDeletionEmailService>();
            email.Setup(e => e.SendConfirmationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>()))
                .Callback<string, string, DateTime>((_, token, _) => { confirmToken = token; confirmEmails++; })
                .Returns(Task.CompletedTask);

            remover = new Mock<IUserDataRemover>();
            remover.Setup(r => r.DeleteSystemAsync(It.IsAny<int>(), It.IsAny<string>()))
                .Callback<int, string>((_, system) => deleted.Add(system)).Returns(Task.CompletedTask);
            remover.Setup(r => r.DeleteAccountAsync(It.IsAny<int>()))
                .Callback<int>(_ => deleted.Add("account")).Returns(Task.CompletedTask);

            service = new DataDeletionRequestService(new DataDeletionRequestRepo(dbFactory), userRepo, email.Object,
                remover.Object, clock, NullLogger<DataDeletionRequestService>.Instance);
        }

        [TestCleanup]
        public async Task Cleanup() => await connection.DisposeAsync();

        static ReqDataDeletion Req(bool deleteAccount = false, params string[] systems) =>
            new() { Systems = systems.Length == 0 ? [DataDeletionSystems.Bookshelf] : systems, DeleteAccount = deleteAccount };

        async Task<DataDeletionRequest> GetOnlyRequestAsync()
        {
            await using var db = await dbFactory.CreateDbContextAsync();
            return await db.DataDeletionRequest.AsNoTracking().SingleAsync();
        }

        [TestMethod]
        public async Task Request_SendsConfirmationEmail_AndStoresOnlyTheTokenHash()
        {
            BaseResp resp = await service.RequestAsync(userId, Req(false, "bookshelf", "financial"));

            Assert.IsTrue(resp.Success);
            Assert.AreEqual(clock.GetUtcNow().UtcDateTime.Add(DataDeletionRequestService.ConfirmLifetime),
                ((ResDataDeletionRequested)resp.Content!).ConfirmationExpiresUtc);
            Assert.IsNotNull(confirmToken);

            DataDeletionRequest saved = await GetOnlyRequestAsync();
            Assert.AreEqual("bookshelf,financial", saved.Systems);
            Assert.AreEqual(Email, saved.Email);
            Assert.AreNotEqual(confirmToken, saved.ConfirmTokenHash);
            Assert.AreEqual(UserSessionService.HashToken(confirmToken!), saved.ConfirmTokenHash);
            Assert.IsNull(saved.ExecutedAt);
            Assert.AreEqual(0, deleted.Count, "pedir não apaga nada");
        }

        [TestMethod]
        public async Task Request_DeleteAccount_SelectsEverySystem()
        {
            Assert.IsTrue((await service.RequestAsync(userId, Req(true))).Success);

            DataDeletionRequest saved = await GetOnlyRequestAsync();
            Assert.IsTrue(saved.DeleteAccount);
            Assert.AreEqual("bookshelf,financial,inventory", saved.Systems);
        }

        [TestMethod]
        public async Task Request_RejectsUnknownOrEmptySystems()
        {
            Assert.IsFalse((await service.RequestAsync(userId, Req(false, "shards"))).Success);
            Assert.IsFalse((await service.RequestAsync(userId, new ReqDataDeletion { Systems = [] })).Success);
            Assert.AreEqual(0, confirmEmails);
        }

        [TestMethod]
        public async Task Request_UnknownUser_Fails()
        {
            Assert.IsFalse((await service.RequestAsync(userId + 999, Req())).Success);
            Assert.AreEqual(0, confirmEmails);
        }

        [TestMethod]
        public async Task Request_EmailFailure_CancelsTheRequest()
        {
            email.Setup(e => e.SendConfirmationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateTime>()))
                .ThrowsAsync(new InvalidOperationException("smtp"));

            BaseResp resp = await service.RequestAsync(userId, Req());

            Assert.IsFalse(resp.Success);
            Assert.AreEqual(ErrorCode.SendEmailError, resp.ErrorCode);
            Assert.IsNotNull((await GetOnlyRequestAsync()).CancelledAt);
        }

        [TestMethod]
        public async Task NewRequest_CancelsThePreviousPendingOne()
        {
            await service.RequestAsync(userId, Req());
            string firstToken = confirmToken!;
            await service.RequestAsync(userId, Req());

            Assert.IsFalse((await service.ConfirmAsync(firstToken)).Success);
            Assert.AreEqual(0, deleted.Count);
            Assert.IsTrue((await service.ConfirmAsync(confirmToken!)).Success);
        }

        [TestMethod]
        public async Task Preview_ShowsWhatWillBeDeleted_WithoutDeletingAnything()
        {
            await service.RequestAsync(userId, Req(false, "bookshelf", "inventory"));

            BaseResp resp = await service.PreviewAsync(confirmToken!);

            Assert.IsTrue(resp.Success);
            ResDataDeletionPreview preview = (ResDataDeletionPreview)resp.Content!;
            CollectionAssert.AreEqual(new[] { "bookshelf", "inventory" }, preview.Systems.ToArray());
            Assert.IsFalse(preview.DeleteAccount);
            Assert.AreEqual(0, deleted.Count);
            Assert.IsNull((await GetOnlyRequestAsync()).ExecutedAt);
        }

        [TestMethod]
        public async Task Preview_InvalidOrExpiredLink_Fails()
        {
            await service.RequestAsync(userId, Req());

            Assert.IsFalse((await service.PreviewAsync("nao-existe")).Success);

            clock.Advance(DataDeletionRequestService.ConfirmLifetime + TimeSpan.FromMinutes(1));
            Assert.IsFalse((await service.PreviewAsync(confirmToken!)).Success);
        }

        [TestMethod]
        public async Task Confirm_DeletesEachSelectedSystem_AndMarksTheRequestAsExecuted()
        {
            await service.RequestAsync(userId, Req(false, "bookshelf", "financial"));
            clock.Advance(TimeSpan.FromHours(3));

            Assert.IsTrue((await service.ConfirmAsync(confirmToken!)).Success);

            CollectionAssert.AreEqual(new[] { "bookshelf", "financial" }, deleted);
            Assert.AreEqual(clock.GetUtcNow().UtcDateTime, (await GetOnlyRequestAsync()).ExecutedAt);
            remover.Verify(r => r.DeleteSystemAsync(userId, "bookshelf"), Times.Once);
        }

        [TestMethod]
        public async Task Confirm_DeleteAccount_DeletesTheAccountOnly()
        {
            await service.RequestAsync(userId, Req(true));

            Assert.IsTrue((await service.ConfirmAsync(confirmToken!)).Success);

            CollectionAssert.AreEqual(new[] { "account" }, deleted);
        }

        [TestMethod]
        public async Task Confirm_Twice_DoesNotDeleteAgain()
        {
            await service.RequestAsync(userId, Req());
            await service.ConfirmAsync(confirmToken!);

            Assert.IsTrue((await service.ConfirmAsync(confirmToken!)).Success);
            Assert.AreEqual(1, deleted.Count);
        }

        [TestMethod]
        public async Task Confirm_AfterTheLinkExpired_DeletesNothing()
        {
            await service.RequestAsync(userId, Req());
            clock.Advance(DataDeletionRequestService.ConfirmLifetime + TimeSpan.FromMinutes(1));

            Assert.IsFalse((await service.ConfirmAsync(confirmToken!)).Success);
            Assert.AreEqual(0, deleted.Count);
            Assert.IsNull((await GetOnlyRequestAsync()).ExecutedAt);
        }

        [TestMethod]
        public async Task Confirm_UnknownToken_Fails()
        {
            await service.RequestAsync(userId, Req());

            Assert.IsFalse((await service.ConfirmAsync("nao-existe")).Success);
            Assert.AreEqual(0, deleted.Count);
        }

        [TestMethod]
        public async Task Confirm_WhenDeletionFails_KeepsTheRequestPending_AndTheSameLinkWorksAgain()
        {
            await service.RequestAsync(userId, Req());
            remover.Setup(r => r.DeleteSystemAsync(It.IsAny<int>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("db"));

            BaseResp failed = await service.ConfirmAsync(confirmToken!);

            Assert.IsFalse(failed.Success);
            Assert.AreEqual(ErrorCode.ErrorDeletingObject, failed.ErrorCode);
            Assert.IsNull((await GetOnlyRequestAsync()).ExecutedAt);

            remover.Setup(r => r.DeleteSystemAsync(It.IsAny<int>(), It.IsAny<string>()))
                .Callback<int, string>((_, system) => deleted.Add(system)).Returns(Task.CompletedTask);

            Assert.IsTrue((await service.ConfirmAsync(confirmToken!)).Success);
            Assert.IsNotNull((await GetOnlyRequestAsync()).ExecutedAt);
        }

        sealed class Factory(DbContextOptions<UserManagementDbCtx> options) : IDbContextFactory<UserManagementDbCtx>
        {
            public UserManagementDbCtx CreateDbContext() => new(options);
        }
    }
}
