using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Repo;
using FinancialService.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FinancialServiceTests
{
    [TestClass]
    public class CategoryOwnershipTests
    {
        private const int Uid = 1;
        private const int OwnAccount = 1, OtherUserAccount = 2;
        private const int OwnCategory = 1, OwnInactive = 2, SystemCategory = 3, OtherUserCategory = 4;

        private TestFactory _factory = null!;
        private TransactionService _transactions = null!;
        private RecurringRuleService _rules = null!;
        private TransactionCategoryService _categories = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _factory = new TestFactory(new DbContextOptionsBuilder<FinancialDbctx>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

            using var db = _factory.CreateDbContext();
            db.Account.AddRange(
                new AccountDTO { Id = OwnAccount, Name = "Own", UserId = Uid, CreatedAt = DateTime.UtcNow },
                new AccountDTO { Id = OtherUserAccount, Name = "Other", UserId = 2, CreatedAt = DateTime.UtcNow });
            db.TransactionCategory.AddRange(
                Category(OwnCategory, Uid), Category(OwnInactive, Uid, inactive: true),
                Category(SystemCategory, null), Category(OtherUserCategory, 2));
            await db.SaveChangesAsync();

            var accounts = new AccountRepo(_factory);
            var categories = new TransactionCategoryRepo(_factory);
            _transactions = new TransactionService(new TransactionRepo(_factory), accounts, categories);
            _rules = new RecurringRuleService(new RecurringRuleRepo(_factory), accounts, categories);
            _categories = new TransactionCategoryService(categories);
        }

        private static TransactionCategoryDTO Category(int id, int? uid, bool inactive = false) => new()
        {
            Id = id, Name = $"Category {id}", UserId = uid, SystemDefault = uid is null, Inactive = inactive, CreatedAt = DateTime.UtcNow,
        };

        private static TransactionReq Expense(int? categoryId) => new()
        {
            TransactionId = Guid.NewGuid(),
            Description = "Expense",
            Date = new DateTime(2026, 1, 10),
            Amount = -10m,
            Type = TransactionType.Expense,
            AccountId = OwnAccount,
            CategoryId = categoryId,
        };

        private static RecurringRuleReq Rule(int? categoryId, int? accountId) => new()
        {
            RecurringRuleId = Guid.NewGuid(),
            Description = "Rule",
            Amount = -10m,
            Type = TransactionType.Expense,
            Frequency = Frequency.Monthly,
            StartDate = new DateTime(2026, 1, 1),
            CategoryId = categoryId,
            AccountId = accountId,
        };

        /// <summary>A transaction saved before the validation existed.</summary>
        private async Task<TransactionDTO> AddOldTransactionAsync(int categoryId)
        {
            using var db = _factory.CreateDbContext();
            TransactionDTO old = new()
            {
                Description = "Old", UserId = Uid, AccountId = OwnAccount, CategoryId = categoryId,
                TransactionId = Guid.NewGuid(), Type = TransactionType.Expense, CreatedAt = DateTime.UtcNow,
            };
            db.Add(old);
            await db.SaveChangesAsync();
            return old;
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow(OwnCategory)]
        [DataRow(OwnInactive)]
        [DataRow(SystemCategory)]
        public async Task Transaction_WithOwnOrSystemCategory_IsSaved(int? categoryId)
        {
            var saved = await _transactions.AddAsync(Expense(categoryId), Uid);

            Assert.AreEqual(categoryId, saved.CategoryId);
        }

        [TestMethod]
        [DataRow(OtherUserCategory, true)]
        [DataRow(OtherUserCategory, false)]
        [DataRow(999, true)]
        public async Task Transaction_WithCategoryOfAnotherUser_IsRejected(int categoryId, bool withGuid)
        {
            TransactionReq req = Expense(categoryId);
            if (!withGuid) req = req with { TransactionId = null };

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _transactions.AddAsync(req, Uid));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(0, await db.Transaction.CountAsync());
        }

        [TestMethod]
        public async Task Transaction_ChangedToCategoryOfAnotherUser_IsRejectedInBothRoutes()
        {
            TransactionReq req = Expense(OwnCategory);
            int id = (await _transactions.AddAsync(req, Uid)).Id;
            TransactionReq changed = req with { CategoryId = OtherUserCategory };

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _transactions.AddAsync(changed, Uid));
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _transactions.UpdateAsync(id, changed, Uid));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(OwnCategory, (await db.Transaction.SingleAsync()).CategoryId);
        }

        [TestMethod]
        public async Task OldTransaction_WithCategoryOfAnotherUser_CanStillBeEditedAndDeleted()
        {
            TransactionDTO old = await AddOldTransactionAsync(OtherUserCategory);
            TransactionReq req = Expense(OtherUserCategory) with { TransactionId = old.TransactionId, Description = "Edited" };

            await _transactions.AddAsync(req, Uid);
            await _transactions.UpdateAsync(old.Id, req with { Inactive = true }, Uid);

            using var db = _factory.CreateDbContext();
            var stored = await db.Transaction.SingleAsync();
            Assert.AreEqual("Edited", stored.Description);
            Assert.IsTrue(stored.Inactive);
        }

        [TestMethod]
        public async Task Rule_WithOwnReferences_IsSaved()
        {
            await _rules.AddOrUpdateAsync(Rule(OwnCategory, OwnAccount), Uid);
            await _rules.AddOrUpdateAsync(Rule(SystemCategory, null), Uid);

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(2, await db.RecurringRule.CountAsync());
        }

        [TestMethod]
        [DataRow(OtherUserCategory, OwnAccount)]
        [DataRow(OwnCategory, OtherUserAccount)]
        public async Task Rule_WithReferencesOfAnotherUser_IsRejected(int categoryId, int accountId)
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _rules.AddOrUpdateAsync(Rule(categoryId, accountId), Uid));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(0, await db.RecurringRule.CountAsync());
        }

        private static TransactionCategoryReq Subcategory(int? parentId, bool withGuid = true) => new()
        {
            CategoryId = withGuid ? Guid.NewGuid() : null, Name = "Subcategory", ParentTransactionCategoryId = parentId,
        };

        [TestMethod]
        [DataRow(null)]
        [DataRow(OwnCategory)]
        [DataRow(OwnInactive)]
        [DataRow(SystemCategory)]
        public async Task Subcategory_WithOwnOrSystemParent_IsSaved(int? parentId)
        {
            int id = (await _categories.UpsertAsync(Subcategory(parentId), Uid)).Id;

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(parentId, (await db.TransactionCategory.SingleAsync(c => c.Id == id)).ParentTransactionCategoryId);
        }

        [TestMethod]
        [DataRow(OtherUserCategory, true)]
        [DataRow(OtherUserCategory, false)]
        [DataRow(999, true)]
        public async Task Subcategory_WithParentOfAnotherUser_IsRejected(int parentId, bool withGuid)
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _categories.UpsertAsync(Subcategory(parentId, withGuid), Uid));

            using var db = _factory.CreateDbContext();
            Assert.IsFalse(await db.TransactionCategory.AnyAsync(c => c.Name == "Subcategory"));
        }

        [TestMethod]
        public async Task Subcategory_MovedToParentOfAnotherUser_IsRejected()
        {
            TransactionCategoryReq req = Subcategory(OwnCategory);
            int id = (await _categories.UpsertAsync(req, Uid)).Id;

            await Assert.ThrowsExactlyAsync<ArgumentException>(
                () => _categories.UpsertAsync(req with { ParentTransactionCategoryId = OtherUserCategory }, Uid));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(OwnCategory, (await db.TransactionCategory.SingleAsync(c => c.Id == id)).ParentTransactionCategoryId);
        }

        [TestMethod]
        public async Task OldSubcategory_WithParentOfAnotherUser_CanStillBeInactivated()
        {
            TransactionCategoryReq req = Subcategory(OtherUserCategory);
            using (var setup = _factory.CreateDbContext())
            {
                setup.Add(new TransactionCategoryDTO
                {
                    CategoryId = req.CategoryId, Name = "Old", UserId = Uid, ParentTransactionCategoryId = OtherUserCategory, CreatedAt = DateTime.UtcNow,
                });
                await setup.SaveChangesAsync();
            }

            await _categories.UpsertAsync(req with { Inactive = true }, Uid);

            using var db = _factory.CreateDbContext();
            Assert.IsTrue((await db.TransactionCategory.SingleAsync(c => c.CategoryId == req.CategoryId)).Inactive);
        }

        private sealed class TestFactory(DbContextOptions<FinancialDbctx> options) : IDbContextFactory<FinancialDbctx>
        {
            public FinancialDbctx CreateDbContext() => new(options);
        }
    }
}
