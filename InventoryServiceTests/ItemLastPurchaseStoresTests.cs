using InventoryModels.DTOs;
using InventoryRepos;
using Microsoft.EntityFrameworkCore;

namespace InventoryBLL.Tests
{
    [TestClass()]
    public class ItemLastPurchaseStoresTests
    {
        private sealed class DbCtxFactory(DbContextOptions<InventoryDbCtx> options) : IDbContextFactory<InventoryDbCtx>
        {
            public InventoryDbCtx CreateDbContext() => new(options);
        }

        private static Item NewItem(string? store, int day, int uid = 1, bool inactive = false) => new()
        {
            UserId = uid,
            Name = "Item",
            AcquisitionDate = new DateOnly(2026, 1, 1),
            ItemSituationId = 1,
            CategoryId = 1,
            AcquisitionTypeId = 1,
            PurchaseStore = store,
            Inactive = inactive,
            CreatedAt = new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc),
            UpdatedAt = new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc),
        };

        [TestMethod()]
        public async Task GetLastPurchaseStores_Returns_Distinct_Stores_By_Most_Recent_Purchase()
        {
            DbContextOptions<InventoryDbCtx> options = new DbContextOptionsBuilder<InventoryDbCtx>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            using (InventoryDbCtx context = new(options))
            {
                context.Item.AddRange(
                    NewItem("Amazon", 1),
                    NewItem("Shopee", 2),
                    NewItem("Kabum", 3),
                    NewItem("Leroy", 4),
                    NewItem("Havan", 5),
                    NewItem("Atacadão", 6),
                    NewItem("Amazon", 7),
                    NewItem("", 8),
                    NewItem(null, 9),
                    NewItem("Excluída", 10, inactive: true),
                    NewItem("De outro usuário", 11, uid: 2));
                await context.SaveChangesAsync();
            }

            List<string> stores = await new ItemRepo(new DbCtxFactory(options)).GetLastPurchaseStores(1, 5);

            CollectionAssert.AreEqual(new[] { "Amazon", "Atacadão", "Havan", "Leroy", "Kabum" }, stores);
        }
    }
}
