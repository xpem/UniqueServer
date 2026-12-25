using Financial.Model.DTO;
using Financial.Repo;
using Financial.Service;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FinancialTests
{
    // SQLite instead of the in-memory provider, which supports neither ExecuteDelete nor foreign keys.
    [TestClass]
    public class FinancialDataRepoTests
    {
        private SqliteConnection _connection = null!;
        private TestFactory _factory = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _factory = new TestFactory(new DbContextOptionsBuilder<FinancialDbctx>().UseSqlite(_connection).Options);

            using var db = _factory.CreateDbContext();
            await db.Database.EnsureCreatedAsync();

            db.TransactionCategory.Add(new TransactionCategoryDTO { Name = "Default", SystemDefault = true, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();

            await AddUserDataAsync(uid: 1);
            await AddUserDataAsync(uid: 2);
        }

        [TestCleanup]
        public void Cleanup() => _connection.Dispose();

        private async Task AddUserDataAsync(int uid)
        {
            using var db = _factory.CreateDbContext();
            var account = new AccountDTO { Name = "Account", UserId = uid, AccountId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow };
            var category = new TransactionCategoryDTO { Name = "Own", UserId = uid, CategoryId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow };
            db.AddRange(account, category);
            await db.SaveChangesAsync();

            db.Add(new TransactionDTO { Description = "T", UserId = uid, AccountId = account.Id, CategoryId = category.Id, TransactionId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow });
            db.Add(new RecurringRuleDTO { UserId = uid, AccountId = account.Id, RecurringRuleId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }

        private async Task<int[]> CountAsync(int uid)
        {
            using var db = _factory.CreateDbContext();
            return
            [
                await db.Transaction.CountAsync(x => x.UserId == uid),
                await db.RecurringRule.CountAsync(x => x.UserId == uid),
                await db.Account.CountAsync(x => x.UserId == uid),
                await db.TransactionCategory.CountAsync(x => x.UserId == uid),
                await db.FinancialHistoric.CountAsync(x => x.UserId == uid),
            ];
        }

        [TestMethod]
        public async Task DeleteAll_RemovesEverythingOfTheUserAndNothingElse()
        {
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 4 }, await CountAsync(1));

            FinancialUserDataEraser eraser = new(new FinancialDataRepo(_factory));
            Assert.AreEqual("financial", eraser.System);
            await eraser.DeleteAllAsync(1);

            CollectionAssert.AreEqual(new[] { 0, 0, 0, 0, 0 }, await CountAsync(1));
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 4 }, await CountAsync(2));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(1, await db.TransactionCategory.CountAsync(c => c.SystemDefault));
        }

        [TestMethod]
        public async Task DeleteAll_CategoryUsedBySomeoneElse_IsKeptWithoutOwnerOrName()
        {
            int categoryId;
            using (var db = _factory.CreateDbContext())
            {
                categoryId = (await db.TransactionCategory.SingleAsync(c => c.UserId == 1)).Id;
                var transaction = await db.Transaction.SingleAsync(t => t.UserId == 2);
                transaction.CategoryId = categoryId;
                await db.SaveChangesAsync();
            }

            await new FinancialDataRepo(_factory).DeleteAllAsync(1);

            using var check = _factory.CreateDbContext();
            var kept = await check.TransactionCategory.SingleAsync(c => c.Id == categoryId);
            Assert.IsNull(kept.UserId);
            Assert.AreEqual("Removida", kept.Name);
            Assert.AreEqual(1, await check.Transaction.CountAsync(t => t.UserId == 2));
        }

        [TestMethod]
        public async Task DeleteAll_WhenOneStepFails_KeepsEverything()
        {
            using (var db = _factory.CreateDbContext())
                await db.Database.ExecuteSqlRawAsync(
                    "CREATE TRIGGER fail BEFORE DELETE ON FinancialHistoric BEGIN SELECT RAISE(ABORT, 'fail'); END");

            await Assert.ThrowsExactlyAsync<SqliteException>(() => new FinancialDataRepo(_factory).DeleteAllAsync(1));

            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 4 }, await CountAsync(1));
        }

        private sealed class TestFactory(DbContextOptions<FinancialDbctx> options) : IDbContextFactory<FinancialDbctx>
        {
            public FinancialDbctx CreateDbContext() => new(options);
        }
    }
}
