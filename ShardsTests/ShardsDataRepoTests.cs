using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Rules;
using Shards.Repo;
using Shards.Service;

namespace ShardsTests
{
    // SQLite porque o provider em memória não tem ExecuteDelete nem exclusão em cascata no banco.
    [TestClass]
    public class ShardsDataRepoTests
    {
        [TestMethod]
        public async Task DeleteAll_RemovesThePlayerAndAllProgressOfThatUserOnly()
        {
            using SqliteConnection connection = new("Data Source=:memory:");
            connection.Open();
            TestFactory factory = new(new DbContextOptionsBuilder<ShardsDbctx>().UseSqlite(connection).Options);

            using (var db = factory.CreateDbContext()) await db.Database.EnsureCreatedAsync();
            await AddPlayerAsync(factory, 1);
            await AddPlayerAsync(factory, 2);

            ShardsUserDataEraser eraser = new(new ShardsDataRepo(factory));
            Assert.AreEqual("shards", eraser.System);
            await eraser.DeleteAllAsync(1);

            using var check = factory.CreateDbContext();
            Assert.AreEqual(2, (await check.Player.SingleAsync()).UserId);
            int[] counts =
            [
                await check.PlayerSkill.CountAsync(), await check.Mine.CountAsync(), await check.InventoryItem.CountAsync(),
                await check.PlayerMission.CountAsync(), await check.DailyMission.CountAsync(), await check.Deposit.CountAsync(),
                await check.CollectionCard.CountAsync(), await check.Incursion.CountAsync(), await check.Set<IncursionChamberDTO>().CountAsync(), await check.Set<IncursionGemDTO>().CountAsync(),
                await check.MineVein.CountAsync(),
            ];
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 }, counts);
        }

        [TestMethod]
        public async Task OnlyOneActiveIncursionPerPlayer_IsEnforcedByTheDatabase()
        {
            using SqliteConnection connection = new("Data Source=:memory:");
            connection.Open();
            TestFactory factory = new(new DbContextOptionsBuilder<ShardsDbctx>().UseSqlite(connection).Options);
            using (var db = factory.CreateDbContext()) await db.Database.EnsureCreatedAsync();
            await AddPlayerAsync(factory, 1);

            async Task AddAsync(int route, bool collected)
            {
                using var db = factory.CreateDbContext();
                DateTime now = DateTime.UtcNow;
                db.Add(new IncursionDTO
                {
                    PlayerId = (await db.Player.SingleAsync()).Id, WeekStart = DateOnly.FromDateTime(now), Route = route, CreatedAt = now,
                    SentAtUtc = now, CollectedAtUtc = collected ? now : null,
                });
                await db.SaveChangesAsync();
            }

            await AddAsync(2, collected: true);
            await AddAsync(3, collected: false);
            await AddAsync(4, collected: true);
            await Assert.ThrowsExactlyAsync<DbUpdateException>(() => AddAsync(5, collected: false));
        }

        [TestMethod]
        public async Task DeleteAll_FreesTheMineTheVisitorOccupied_AndTheVisitorOfADeletedOwner()
        {
            using SqliteConnection connection = new("Data Source=:memory:");
            connection.Open();
            TestFactory factory = new(new DbContextOptionsBuilder<ShardsDbctx>().UseSqlite(connection).Options);
            using (var db = factory.CreateDbContext()) await db.Database.EnsureCreatedAsync();
            foreach (int uid in new[] { 1, 2, 3 }) await AddPlayerAsync(factory, uid);

            // o 1 está na mina do 2, e o 2 na do 3
            using (var db = factory.CreateDbContext())
            {
                foreach (int visitor in new[] { 1, 2 })
                {
                    MineVeinDTO vein = await db.MineVein.SingleAsync(v => v.Mine!.Owner!.UserId == visitor + 1);
                    vein.OccupantId = (await db.Player.SingleAsync(p => p.UserId == visitor)).Id;
                    vein.OccupantOre = OreType.Ruby;
                    vein.OccupiedAtUtc = DateTime.UtcNow;
                }

                await db.SaveChangesAsync();
            }

            await new ShardsDataRepo(factory).DeleteAllAsync(2);

            using var check = factory.CreateDbContext();
            Assert.HasCount(2, await check.MineVein.ToListAsync());
            Assert.IsFalse(await check.MineVein.AnyAsync(v => v.OccupantId != null));
        }

        [TestMethod]
        public async Task Occupy_WhenAnotherPlayerWinsTheRace_ReturnsVeinOccupied()
        {
            using SqliteConnection connection = new("Data Source=:memory:");
            connection.Open();
            RaceInterceptor race = new();
            TestFactory factory = new(new DbContextOptionsBuilder<ShardsDbctx>().UseSqlite(connection).AddInterceptors(race).Options);
            using (var db = factory.CreateDbContext()) await db.Database.EnsureCreatedAsync();
            foreach (int uid in new[] { 1, 2, 3 }) await AddPlayerAsync(factory, uid);

            Guid owner;
            using (var db = factory.CreateDbContext()) owner = (await db.Player.SingleAsync(p => p.UserId == 3)).PublicId;
            OccupyVeinReq req = new() { OwnerId = owner.ToString(), MineNumber = 1 };
            GameRules rules = new(Options.Create(GameRulesTestBase.LoadBalance()), TimeProvider.System, new Random(1));
            VeinService service = new(factory, rules, new ShardsMapper(rules));

            // entre a leitura e a gravação do jogador 1, o 2 ocupa a mina e muda a versão da linha
            race.BeforeSave = db => db.Database.ExecuteSqlRawAsync(
                "UPDATE MineVein SET OccupantId = 2, OccupantOre = 1, OccupiedAtUtc = {0}, xmin = 1 WHERE MineId = 3", DateTime.UtcNow);

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => service.OccupyAsync(1, req));
            Assert.AreEqual(ShardsErrorCode.VeinOccupied, ex.Code);
            Assert.IsNull(race.BeforeSave, "a corrida aconteceu");

            using var check = factory.CreateDbContext();
            Assert.AreEqual(2, (await check.MineVein.SingleAsync(v => v.OccupantId != null)).OccupantId);
        }

        [TestMethod]
        public async Task Occupy_SwitchesMines_InsideTheUniqueIndex()
        {
            using SqliteConnection connection = new("Data Source=:memory:");
            connection.Open();
            TestFactory factory = new(new DbContextOptionsBuilder<ShardsDbctx>().UseSqlite(connection).Options);
            using (var db = factory.CreateDbContext()) await db.Database.EnsureCreatedAsync();
            foreach (int uid in new[] { 1, 2, 3 }) await AddPlayerAsync(factory, uid);

            GameRules rules = new(Options.Create(GameRulesTestBase.LoadBalance()), TimeProvider.System, new Random(1));
            VeinService service = new(factory, rules, new ShardsMapper(rules));

            // ida e volta: a linha liberada tem id menor e depois maior que a ocupada
            foreach (int ownerUid in new[] { 2, 3, 2 })
            {
                using var db = factory.CreateDbContext();
                Guid owner = (await db.Player.SingleAsync(p => p.UserId == ownerUid)).PublicId;
                await service.OccupyAsync(1, new OccupyVeinReq { OwnerId = owner.ToString(), MineNumber = 1 });
                Assert.AreEqual(ownerUid, (await db.MineVein.Include(v => v.Mine!.Owner).SingleAsync(v => v.OccupantId != null)).Mine!.Owner!.UserId);
            }
        }

        /// <summary>Roda uma ação uma única vez, logo antes de o contexto gravar.</summary>
        private sealed class RaceInterceptor : SaveChangesInterceptor
        {
            public Func<DbContext, Task>? BeforeSave { get; set; }

            public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            {
                if (BeforeSave is { } action)
                {
                    BeforeSave = null;
                    await action(eventData.Context!);
                }

                return result;
            }
        }

        private static async Task AddPlayerAsync(TestFactory factory, int uid)
        {
            using var db = factory.CreateDbContext();
            DateTime now = DateTime.UtcNow;
            DateOnly day = DateOnly.FromDateTime(now);

            PlayerDTO player = new() { UserId = uid, CreatedAt = now, LastEnergyUpdateUtc = now };
            db.Add(player);
            await db.SaveChangesAsync();

            db.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = default });
            db.Add(new MineDTO { PlayerId = player.Id, MineNumber = 1, CreatedAt = now, LastCartCollectionUtc = now, Vein = new MineVeinDTO { Capacity = 300, Remaining = 300, UpdatedAtUtc = now } });
            db.Add(new InventoryItemDTO { PlayerId = player.Id, OreType = OreType.Quartz });
            db.Add(new CollectionCardDTO { PlayerId = player.Id, OreType = OreType.Ruby });
            db.Add(new PlayerMissionDTO { PlayerId = player.Id, MissionType = default });
            db.Add(new DailyMissionDTO { PlayerId = player.Id, Day = day, DailyType = default });
            db.Add(new DepositDTO
            {
                PlayerId = player.Id, Slot = 1, Ore = OreType.Quartz, WeekStart = day, Element = default,
                DefenseMax = 1, DefenseCurrent = 1, StockMax = 1, StockRemaining = 1, CreatedAt = now,
            });
            db.Add(new IncursionDTO
            {
                PlayerId = player.Id, WeekStart = day, Route = 1, CreatedAt = now,
                Chambers = [new IncursionChamberDTO { Number = 1, Ore = OreType.Ruby, Defense = 1, Reward = 1 }],
                Gems = [new IncursionGemDTO { Chamber = 1, Ore = OreType.Ruby, Stage = ItemStage.Polished, Quantity = 1 }],
            });
            await db.SaveChangesAsync();
        }

        private sealed class TestFactory(DbContextOptions<ShardsDbctx> options) : IDbContextFactory<ShardsDbctx>
        {
            public ShardsDbctx CreateDbContext() => new SqliteShardsDbctx(options);
        }

        // a versão vem da coluna de sistema xmin do Postgres, que o SQLite não tem
        private sealed class SqliteShardsDbctx(DbContextOptions<ShardsDbctx> options) : ShardsDbctx(options)
        {
            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                base.OnModelCreating(modelBuilder);

                foreach (var entity in modelBuilder.Model.GetEntityTypes().ToList())
                    modelBuilder.Entity(entity.ClrType).Property("Version").HasDefaultValue(0u);
            }
        }
    }
}
