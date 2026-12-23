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
    /// <summary>Limpeza de contas de teste: repositório real sobre SQLite em memória e removedor simulado.</summary>
    [TestClass]
    public class TestUserCleanupTests
    {
        SqliteConnection connection = null!;
        Mock<IUserDataRemover> remover = null!;
        TestUserCleanupService service = null!;
        readonly Dictionary<string, int> ids = [];

        [TestInitialize]
        public async Task Setup()
        {
            connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();

            IDbContextFactory<UserManagementDbCtx> factory = new Factory(new DbContextOptionsBuilder<UserManagementDbCtx>().UseSqlite(connection).Options);

            await using (var db = await factory.CreateDbContextAsync())
                await db.Database.EnsureCreatedAsync();

            UserRepo userRepo = new(factory);
            ids.Clear();

            foreach (string email in new[] { "Robo1@Teste.local", "robo2@teste.local", "pessoa@email.com" })
            {
                User user = new() { Name = "n", Email = email, Password = "x", CreatedAt = DateTime.UtcNow, IsGoogleAuth = false };
                await userRepo.CreateAsync(user);
                ids[email] = user.Id;
            }

            remover = new Mock<IUserDataRemover>();
            service = new TestUserCleanupService(userRepo, remover.Object, NullLogger<TestUserCleanupService>.Instance);
        }

        [TestCleanup]
        public void Cleanup() => connection.Dispose();

        static List<ResTestUserDeletion> Results(BaseModels.BaseResp resp) => (List<ResTestUserDeletion>)resp.Content!;

        [TestMethod]
        public async Task Search_FindsByEmailPart_IgnoringCase_AndDeletesNothing()
        {
            var resp = await service.SearchAsync("@TESTE.local");

            var found = (List<ResTestUser>)resp.Content!;
            CollectionAssert.AreEqual(new[] { "Robo1@Teste.local", "robo2@teste.local" }, found.Select(u => u.Email).ToArray());
            remover.VerifyNoOtherCalls();
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("  @ ")]
        public async Task Search_ShortPart_Fails(string? part)
            => Assert.IsFalse((await service.SearchAsync(part)).Success);

        [TestMethod]
        public async Task Delete_RemovesOnlyTheListedAccounts()
        {
            var resp = await service.DeleteAsync(new ReqTestUsersDeletion { Emails = ["robo2@teste.local", "naoexiste@teste.local"] });

            CollectionAssert.AreEqual(new[] { "deleted", "notFound" }, Results(resp).Select(r => r.Status).ToArray());
            remover.Verify(r => r.DeleteAccountAsync(ids["robo2@teste.local"]), Times.Once);
            remover.VerifyNoOtherCalls();
        }

        [TestMethod]
        public async Task Delete_PartOfAnEmail_DoesNotMatch()
        {
            var resp = await service.DeleteAsync(new ReqTestUsersDeletion { Emails = ["@teste.local"] });

            Assert.AreEqual("notFound", Results(resp).Single().Status);
            remover.VerifyNoOtherCalls();
        }

        [TestMethod]
        public async Task Delete_OneFailure_DoesNotStopTheOthers()
        {
            remover.Setup(r => r.DeleteAccountAsync(ids["Robo1@Teste.local"])).ThrowsAsync(new InvalidOperationException());

            var resp = await service.DeleteAsync(new ReqTestUsersDeletion { Emails = ["Robo1@Teste.local", "robo2@teste.local"] });

            CollectionAssert.AreEqual(new[] { "failed", "deleted" }, Results(resp).Select(r => r.Status).ToArray());
        }

        [TestMethod]
        public async Task Delete_EmptyOrTooLongList_Fails()
        {
            string[] tooMany = [.. Enumerable.Range(0, TestUserCleanupService.MaxEmailsPerRequest + 1).Select(i => $"{i}@teste.local")];

            Assert.IsFalse((await service.DeleteAsync(new ReqTestUsersDeletion { Emails = [] })).Success);
            Assert.IsFalse((await service.DeleteAsync(new ReqTestUsersDeletion { Emails = tooMany })).Success);
            remover.VerifyNoOtherCalls();
        }

        [TestMethod]
        public void Key_DisabledWithoutALongKey_AndMatchesOnlyTheSameKey()
        {
            string key = new('k', TestUserCleanupService.MinKeyLength);

            Assert.IsFalse(TestUserCleanupService.IsEnabled(null));
            Assert.IsFalse(TestUserCleanupService.KeyMatches("curta", "curta"));
            Assert.IsFalse(TestUserCleanupService.KeyMatches(key, null));
            Assert.IsFalse(TestUserCleanupService.KeyMatches(key, key + "x"));
            Assert.IsTrue(TestUserCleanupService.KeyMatches(key, key));
        }

        sealed class Factory(DbContextOptions<UserManagementDbCtx> options) : IDbContextFactory<UserManagementDbCtx>
        {
            public UserManagementDbCtx CreateDbContext() => new(options);
        }
    }
}
