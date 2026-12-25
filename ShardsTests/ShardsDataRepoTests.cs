using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Shards.Model.DTO;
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
                await check.CollectionCard.CountAsync(),
            ];
            CollectionAssert.AreEqual(new[] { 1, 1, 1, 1, 1, 1, 1 }, counts);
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
            db.Add(new MineDTO { PlayerId = player.Id, MineNumber = 1, CreatedAt = now, LastCartCollectionUtc = now });
            db.Add(new InventoryItemDTO { PlayerId = player.Id, OreType = OreType.Quartz });
            db.Add(new CollectionCardDTO { PlayerId = player.Id, OreType = OreType.Ruby });
            db.Add(new PlayerMissionDTO { PlayerId = player.Id, MissionType = default });
            db.Add(new DailyMissionDTO { PlayerId = player.Id, Day = day, DailyType = default });
            db.Add(new DepositDTO
            {
                PlayerId = player.Id, Slot = 1, Ore = OreType.Quartz, WeekStart = day, Element = default,
                DefenseMax = 1, DefenseCurrent = 1, StockMax = 1, StockRemaining = 1, CreatedAt = now,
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
