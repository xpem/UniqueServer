using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Model.Res;
using FinancialService.Repo;
using FinancialService.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.Json;

namespace FinancialServiceTests
{
    [TestClass]
    public class FinancialHistoricTests
    {
        private const int Uid = 1;

        private TestFactory _factory = null!;
        private AccountService _accounts = null!;
        private TransactionService _transactions = null!;

        [TestInitialize]
        public void Setup()
        {
            _factory = new TestFactory(new DbContextOptionsBuilder<FinancialDbctx>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

            var accountRepo = new AccountRepo(_factory);
            var transactionRepo = new TransactionRepo(_factory);
            _accounts = new AccountService(accountRepo, transactionRepo);
            _transactions = new TransactionService(transactionRepo, accountRepo, new TransactionCategoryRepo(_factory));
        }

        private async Task<List<FinancialHistoricDTO>> HistoricAsync(FinancialHistoricEntity type)
        {
            using var db = _factory.CreateDbContext();
            return await db.FinancialHistoric.AsNoTracking().Where(h => h.EntityType == type).OrderBy(h => h.Id).ToListAsync();
        }

        private async Task<int> AddAccountAsync(string name) =>
            (await _accounts.CreateAsync(new AccountReq { Name = name, AccountId = Guid.NewGuid() }, Uid)).Id;

        private async Task<(TransactionReq req, int id)> AddTransferAsync()
        {
            TransactionReq req = new()
            {
                TransactionId = Guid.NewGuid(),
                Description = "Transfer",
                Date = new DateTime(2026, 1, 10).AddTicks(1234567), // more precise than the database
                Amount = -100m,
                Type = TransactionType.Transfer,
                AccountId = await AddAccountAsync("A"),
                DestinationAccountId = await AddAccountAsync("B"),
            };
            return (req, (await _transactions.AddAsync(req, Uid)).Id);
        }

        private static JsonElement Json(string? json) => JsonDocument.Parse(json!).RootElement;

        [TestMethod]
        public async Task Creating_RecordsTheNewValues()
        {
            var (req, _) = await AddTransferAsync();

            var historic = (await HistoricAsync(FinancialHistoricEntity.Transaction)).Single();
            Assert.AreEqual(FinancialHistoricAction.Created, historic.Action);
            Assert.AreEqual(Uid, historic.UserId);
            Assert.AreEqual(req.TransactionId, historic.EntityGuid);
            Assert.IsNull(historic.EntityId);
            Assert.IsNull(historic.Before);
            Assert.AreEqual(-100m, Json(historic.After).GetProperty("Amount").GetDecimal());
            Assert.AreEqual("Transfer", Json(historic.After).GetProperty("Type").GetString());
            Assert.IsFalse(Json(historic.After).TryGetProperty("Id", out _)); // EF's temporary id must not leak
        }

        [TestMethod]
        public async Task Editing_RecordsBeforeAndAfter()
        {
            var (req, id) = await AddTransferAsync();
            int other = await AddAccountAsync("C");

            await _transactions.UpdateAsync(id, req with { Amount = -250m, DestinationAccountId = other }, Uid);

            var historic = (await HistoricAsync(FinancialHistoricEntity.Transaction)).Last();
            Assert.AreEqual(FinancialHistoricAction.Updated, historic.Action);
            Assert.AreEqual(id, historic.EntityId);
            Assert.AreEqual(-100m, Json(historic.Before).GetProperty("Amount").GetDecimal());
            Assert.AreEqual(-250m, Json(historic.After).GetProperty("Amount").GetDecimal());
            Assert.AreEqual(req.DestinationAccountId, Json(historic.Before).GetProperty("DestinationAccountId").GetInt32());
            Assert.AreEqual(other, Json(historic.After).GetProperty("DestinationAccountId").GetInt32());
        }

        [TestMethod]
        public async Task DeletingAndRestoring_HaveTheirOwnActions()
        {
            var (req, id) = await AddTransferAsync();

            await _transactions.UpdateAsync(id, req with { Inactive = true }, Uid);
            await _transactions.UpdateAsync(id, req, Uid);

            CollectionAssert.AreEqual(
                new[] { FinancialHistoricAction.Created, FinancialHistoricAction.Deleted, FinancialHistoricAction.Restored },
                (await HistoricAsync(FinancialHistoricEntity.Transaction)).Select(h => h.Action).ToArray());
        }

        [TestMethod]
        public async Task SavingWithoutChanges_RecordsNothing()
        {
            var (req, id) = await AddTransferAsync();

            await _transactions.UpdateAsync(id, req, Uid);

            Assert.AreEqual(1, (await HistoricAsync(FinancialHistoricEntity.Transaction)).Count);
        }

        [TestMethod]
        public async Task Accounts_IgnoreTheCalculatedBalanceButRecordEdits()
        {
            var (req, _) = await AddTransferAsync();

            await _accounts.RecalculateBalanceAsync(req.AccountId, Uid);
            Assert.AreEqual(2, (await HistoricAsync(FinancialHistoricEntity.Account)).Count); // only the two creations

            await _accounts.UpdateAsync(req.AccountId, new AccountReq { Name = "Renamed" }, Uid);

            var historic = (await HistoricAsync(FinancialHistoricEntity.Account)).Last();
            Assert.AreEqual(FinancialHistoricAction.Updated, historic.Action);
            Assert.AreEqual("A", Json(historic.Before).GetProperty("Name").GetString());
            Assert.AreEqual("Renamed", Json(historic.After).GetProperty("Name").GetString());
        }

        [TestMethod]
        public async Task RulesAndCategories_AreRecorded()
        {
            var rules = new RecurringRuleService(new RecurringRuleRepo(_factory), new AccountRepo(_factory), new TransactionCategoryRepo(_factory));
            RecurringRuleReq rule = new()
            {
                RecurringRuleId = Guid.NewGuid(),
                Description = "Rent",
                Amount = -1000m,
                Type = TransactionType.Expense,
                Frequency = Frequency.Monthly,
                StartDate = new DateTime(2026, 1, 1),
            };
            await rules.AddOrUpdateAsync(rule, Uid);
            rule.Amount = -1100m;
            await rules.AddOrUpdateAsync(rule, Uid);

            var categories = new TransactionCategoryService(new TransactionCategoryRepo(_factory));
            await categories.UpsertAsync(new TransactionCategoryReq { CategoryId = Guid.NewGuid(), Name = "Home" }, Uid);

            var ruleHistoric = await HistoricAsync(FinancialHistoricEntity.RecurringRule);
            Assert.AreEqual(2, ruleHistoric.Count);
            Assert.AreEqual(-1000m, Json(ruleHistoric[1].Before).GetProperty("Amount").GetDecimal());
            Assert.AreEqual(1, (await HistoricAsync(FinancialHistoricEntity.TransactionCategory)).Count);
        }

        [TestMethod]
        public async Task Historic_CannotBeEditedOrRemoved()
        {
            await AddAccountAsync("A");

            using var db = _factory.CreateDbContext();
            var historic = await db.FinancialHistoric.SingleAsync();

            historic.UserId = 2;
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => db.SaveChangesAsync());

            db.FinancialHistoric.Remove(historic);
            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        private FinancialHistoricService Query => new(new FinancialHistoricRepo(_factory));

        [TestMethod]
        public async Task Query_ShowsOnlyWhatChangedWithAccountNames()
        {
            var (req, id) = await AddTransferAsync();
            int other = await AddAccountAsync("C");
            await _transactions.UpdateAsync(id, req with { Amount = -250.5m, DestinationAccountId = other }, Uid);

            var page = await Query.GetAsync(Uid, FinancialHistoricEntity.Transaction, req.TransactionId, null);

            Assert.IsNull(page.NextBeforeId);
            Assert.AreEqual(2, page.Items.Count);
            Assert.AreEqual(FinancialHistoricAction.Updated, page.Items[0].Action); // latest first
            Assert.AreEqual("Transfer", page.Items[0].Title);
            CollectionAssert.AreEqual(
                new[] { new FinancialHistoricFieldRes("Amount", "-100.00", "-250.50"), new FinancialHistoricFieldRes("DestinationAccountId", "B", "C") },
                page.Items[0].Fields);
            CollectionAssert.Contains(page.Items[1].Fields, new FinancialHistoricFieldRes("AccountId", null, "A"));
            CollectionAssert.Contains(page.Items[1].Fields, new FinancialHistoricFieldRes("Date", null, "2026-01-10"));
        }

        [TestMethod]
        public async Task Query_OfADeletedRecordStillShowsItsValues()
        {
            var (req, id) = await AddTransferAsync();
            await _transactions.UpdateAsync(id, req with { Inactive = true }, Uid);

            var deleted = (await Query.GetAsync(Uid, null, null, null)).Items[0];

            Assert.AreEqual(FinancialHistoricAction.Deleted, deleted.Action);
            CollectionAssert.Contains(deleted.Fields, new FinancialHistoricFieldRes("Amount", null, "-100.00"));
        }

        [TestMethod]
        public async Task Query_NeverShowsAnotherUser()
        {
            var (req, _) = await AddTransferAsync();

            Assert.AreEqual(0, (await Query.GetAsync(2, null, null, null)).Items.Count);
            Assert.AreEqual(0, (await Query.GetAsync(2, FinancialHistoricEntity.Transaction, req.TransactionId, null)).Items.Count);
        }

        [TestMethod]
        public async Task Query_PagesWithoutRepeatingAndHidesInternalChanges()
        {
            using (var db = _factory.CreateDbContext())
            {
                for (int i = 1; i <= FinancialHistoricService.PageSize + 5; i++)
                    db.FinancialHistoric.Add(new FinancialHistoricDTO
                    {
                        CreatedAt = DateTime.UtcNow, UserId = Uid, EntityType = FinancialHistoricEntity.Transaction, Action = FinancialHistoricAction.Updated,
                        // same value with another scale, except in the odd ones
                        Before = """{"Amount":100}""", After = i % 2 == 0 ? """{"Amount":100.00,"IsCustomized":true}""" : """{"Amount":200}""",
                    });
                await db.SaveChangesAsync();
            }

            var first = await Query.GetAsync(Uid, null, null, null);
            var second = await Query.GetAsync(Uid, null, null, first.NextBeforeId);

            Assert.IsNotNull(first.NextBeforeId);
            Assert.IsNull(second.NextBeforeId);
            var ids = first.Items.Concat(second.Items).Select(i => i.Id).ToList();
            Assert.AreEqual((FinancialHistoricService.PageSize + 5 + 1) / 2, ids.Distinct().Count());
            Assert.AreEqual(ids.Count, ids.Distinct().Count());
        }

        private sealed class TestFactory(DbContextOptions<FinancialDbctx> options) : IDbContextFactory<FinancialDbctx>
        {
            public FinancialDbctx CreateDbContext() => new(options);
        }
    }
}
