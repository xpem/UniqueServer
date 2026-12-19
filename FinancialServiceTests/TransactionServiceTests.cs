using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Repo;
using FinancialService.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FinancialServiceTests
{
    [TestClass]
    public class TransactionServiceTests
    {
        private const int Uid = 1;
        private const int Origin = 1;
        private const int Destination = 2;
        private const int OtherUserAccount = 3;

        private TestFactory _factory = null!;
        private TransactionService _service = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _factory = new TestFactory(new DbContextOptionsBuilder<FinancialDbctx>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

            using var db = _factory.CreateDbContext();
            db.Account.AddRange(Account(Origin, Uid), Account(Destination, Uid), Account(OtherUserAccount, uid: 2));
            await db.SaveChangesAsync();

            _service = new TransactionService(new TransactionRepo(_factory), new AccountRepo(_factory), new TransactionCategoryRepo(_factory));
        }

        private static AccountDTO Account(int id, int uid) => new()
        {
            Id = id,
            Name = $"Account {id}",
            UserId = uid,
            AccountId = Guid.NewGuid(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };

        private static TransactionReq Transfer() => new()
        {
            TransactionId = Guid.NewGuid(),
            Description = "Transfer",
            Date = new DateTime(2026, 1, 10),
            Amount = -100m,
            Type = TransactionType.Transfer,
            AccountId = Origin,
            DestinationAccountId = Destination,
        };

        private async Task<List<TransactionDTO>> StoredAsync()
        {
            using var db = _factory.CreateDbContext();
            return await db.Transaction.AsNoTracking().ToListAsync();
        }

        private static IEnumerable<object[]> InvalidTransfers =>
        [
            ["no destination", Transfer() with { DestinationAccountId = null }],
            ["same account", Transfer() with { DestinationAccountId = Origin }],
            ["zero amount", Transfer() with { Amount = 0 }],
            ["positive amount", Transfer() with { Amount = 100m }],
            ["origin of another user", Transfer() with { AccountId = OtherUserAccount }],
            ["destination of another user", Transfer() with { DestinationAccountId = OtherUserAccount }],
            ["unknown destination", Transfer() with { DestinationAccountId = 999 }],
        ];

        [TestMethod]
        public async Task Add_ValidTransfer_IsSaved()
        {
            await _service.AddAsync(Transfer(), Uid);

            var saved = (await StoredAsync()).Single();
            Assert.AreEqual(Origin, saved.AccountId);
            Assert.AreEqual(Destination, saved.DestinationAccountId);
            Assert.AreEqual(-100m, saved.Amount);
        }

        [TestMethod]
        [DynamicData(nameof(InvalidTransfers))]
        public async Task Add_InvalidTransfer_IsRejectedAndNotSaved(string reason, TransactionReq req)
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _service.AddAsync(req, Uid), reason);

            Assert.AreEqual(0, (await StoredAsync()).Count);
        }

        [TestMethod]
        [DynamicData(nameof(InvalidTransfers))]
        public async Task Update_InvalidTransfer_IsRejectedAndKeepsTheStoredValues(string reason, TransactionReq req)
        {
            var saved = await _service.AddAsync(Transfer(), Uid);

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _service.UpdateAsync(saved.Id, req, Uid), reason);

            var stored = (await StoredAsync()).Single();
            Assert.AreEqual(Origin, stored.AccountId);
            Assert.AreEqual(Destination, stored.DestinationAccountId);
            Assert.AreEqual(-100m, stored.Amount);
        }

        [TestMethod]
        public async Task Update_DeletingAnInvalidTransferSavedInThePast_IsAllowed()
        {
            using (var db = _factory.CreateDbContext())
            {
                db.Transaction.Add(new TransactionDTO
                {
                    Id = 50,
                    Description = "Old",
                    Amount = -10m,
                    Type = TransactionType.Transfer,
                    AccountId = Origin,
                    UserId = Uid,
                    CreatedAt = DateTime.UtcNow,
                });
                await db.SaveChangesAsync();
            }

            await _service.UpdateAsync(50, Transfer() with { DestinationAccountId = null, Inactive = true }, Uid);

            Assert.IsTrue((await StoredAsync()).Single().Inactive);
        }

        [TestMethod]
        public async Task Add_ExpenseInAnotherUsersAccount_IsRejected()
        {
            var req = Transfer() with
            {
                Type = TransactionType.Expense,
                AccountId = OtherUserAccount,
                DestinationAccountId = null,
            };

            await Assert.ThrowsExactlyAsync<ArgumentException>(() => _service.AddAsync(req, Uid));
        }

        [TestMethod]
        [DataRow(TransactionType.Income, 10)]
        [DataRow(TransactionType.Expense, -10)]
        [DataRow(TransactionType.Adjustment, 10)]
        public async Task Add_OtherTypes_AreNotAffectedByTheTransferRules(TransactionType type, int amount)
        {
            await _service.AddAsync(Transfer() with { Type = type, Amount = amount, DestinationAccountId = null }, Uid);

            Assert.AreEqual(1, (await StoredAsync()).Count);
        }

        private sealed class TestFactory(DbContextOptions<FinancialDbctx> options) : IDbContextFactory<FinancialDbctx>
        {
            public FinancialDbctx CreateDbContext() => new(options);
        }
    }
}
