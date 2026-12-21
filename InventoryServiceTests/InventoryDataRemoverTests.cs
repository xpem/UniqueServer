using InventoryModels.DTOs;
using InventoryRepos;
using InventoryServices.Service;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace InventoryServicesTests
{
    // SQLite porque o provider em memória não tem ExecuteDelete nem chaves estrangeiras.
    [TestClass]
    public class InventoryDataRemoverTests
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        private SqliteConnection _connection = null!;
        private TestFactory _factory = null!;

        [TestInitialize]
        public async Task Setup()
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
            _factory = new TestFactory(new DbContextOptionsBuilder<InventoryDbCtx>().UseSqlite(_connection).Options);
            Directory.CreateDirectory(Path.Combine(_folder, "thumbs"));

            // cria as tabelas e os valores padrão do sistema
            using (var db = _factory.CreateDbContext())
            {
                await db.Database.EnsureCreatedAsync();
                InventoryInitializeDB.CreateBaseCategories(db);
                InventoryInitializeDB.CreateBaseItemSituation(db);
                InventoryInitializeDB.CreateBaseAcquisitionType(db);
                InventoryInitializeDB.CreateBaseItemHistoricTypes(db);
                InventoryInitializeDB.CreateBaseItemHistoricItemFields(db);
                InventoryInitializeDB.CreateBaseCategoryHistoricTypes(db);
                InventoryInitializeDB.CreateBaseSubCategoryHistoricTypes(db);
                await db.SaveChangesAsync();
            }

            await AddUserDataAsync(1);
            await AddUserDataAsync(2);
        }

        [TestCleanup]
        public void Cleanup()
        {
            _connection.Dispose();
            Directory.Delete(_folder, recursive: true);
        }

        private async Task AddUserDataAsync(int uid)
        {
            using var db = _factory.CreateDbContext();
            DateTime now = DateTime.UtcNow;

            Category category = new() { Name = "Minha", Color = "#fff", UserId = uid, CreatedAt = now };
            db.Add(category);
            await db.SaveChangesAsync();

            SubCategory subCategory = new() { Name = "Minha sub", CategoryId = category.Id, UserId = uid, CreatedAt = now };
            db.Add(subCategory);
            await db.SaveChangesAsync();

            Item parent = NewItem(uid, category.Id, subCategory.Id);
            parent.Image1 = $"{uid}-a.png";
            parent.Image2 = $"{uid}-b.png";
            db.Add(parent);
            await db.SaveChangesAsync();

            Item child = NewItem(uid, category.Id, subCategory.Id);
            child.ParentItemId = parent.Id;
            child.Inactive = true;
            db.Add(child);

            db.Add(new ItemHistoric
            {
                ItemId = parent.Id, UserId = uid, ItemHistoricTypeId = 1, CreatedAt = now,
                ItemHistoricItems = [new() { ItemHistoricItemFieldId = 1, UpdatedFrom = "a", UpdatedTo = "b", ItemHistoricId = 0, CreatedAt = now }],
            });
            db.Add(new CategoryHistoric { CategoryId = category.Id, UserId = uid, CategoryHistoricTypeId = 1, CreatedAt = now });
            db.Add(new SubCategoryHistoric { SubCategoryId = subCategory.Id, UserId = uid, SubCategoryHistoricTypeId = 1, CreatedAt = now });
            await db.SaveChangesAsync();

            foreach (string name in new[] { $"{uid}-a.png", $"{uid}-b.png", Path.Combine("thumbs", $"{uid}-a.png.jpg") })
                await File.WriteAllTextAsync(Path.Combine(_folder, name), "x");
        }

        private static Item NewItem(int uid, int categoryId, int? subCategoryId) => new()
        {
            UserId = uid, Name = "Item", CategoryId = categoryId, SubCategoryId = subCategoryId, ItemSituationId = 1, AcquisitionTypeId = 1,
            AcquisitionDate = new DateOnly(2026, 1, 1), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };

        private async Task<int[]> CountAsync(int uid)
        {
            using var db = _factory.CreateDbContext();
            return
            [
                await db.Item.CountAsync(x => x.UserId == uid),
                await db.Category.CountAsync(x => x.UserId == uid),
                await db.SubCategory.CountAsync(x => x.UserId == uid),
                await db.ItemHistoric.CountAsync(x => x.UserId == uid),
                await db.CategoryHistoric.CountAsync(x => x.UserId == uid),
                await db.SubCategoryHistoric.CountAsync(x => x.UserId == uid),
                Directory.GetFiles(_folder, $"{uid}-*", SearchOption.AllDirectories).Length,
            ];
        }

        [TestMethod]
        public async Task Remover_Deletes_Everything_Of_The_User_And_Nothing_Else()
        {
            CollectionAssert.AreEqual(new[] { 2, 1, 1, 1, 1, 1, 3 }, await CountAsync(1));

            await new InventoryDataRemover(new InventoryDataRepo(_factory), _folder).DeleteAllAsync(1);

            CollectionAssert.AreEqual(new[] { 0, 0, 0, 0, 0, 0, 0 }, await CountAsync(1));
            CollectionAssert.AreEqual(new[] { 2, 1, 1, 1, 1, 1, 3 }, await CountAsync(2));

            using var db = _factory.CreateDbContext();
            Assert.AreEqual(1, await db.ItemHistoricItem.CountAsync());
            Assert.AreEqual(3, await db.Category.CountAsync(x => x.SystemDefault));
        }

        [TestMethod]
        public async Task Category_Used_By_Someone_Else_Is_Kept_Without_Owner_Or_Name()
        {
            int categoryId, subCategoryId, itemId;
            using (var db = _factory.CreateDbContext())
            {
                SubCategory mine = await db.SubCategory.SingleAsync(x => x.UserId == 1);
                Item item = NewItem(2, mine.CategoryId, mine.Id);
                db.Add(item);
                await db.SaveChangesAsync();
                (categoryId, subCategoryId, itemId) = (mine.CategoryId, mine.Id, item.Id);
            }

            await new InventoryDataRemover(new InventoryDataRepo(_factory), _folder).DeleteAllAsync(1);

            using var check = _factory.CreateDbContext();
            Assert.IsTrue(await check.Item.AnyAsync(x => x.Id == itemId));
            Category category = await check.Category.SingleAsync(x => x.Id == categoryId);
            SubCategory subCategory = await check.SubCategory.SingleAsync(x => x.Id == subCategoryId);
            Assert.AreEqual((null, "Removida"), (category.UserId, category.Name));
            Assert.AreEqual((null, "Removida"), (subCategory.UserId, subCategory.Name));
        }

        private sealed class TestFactory(DbContextOptions<InventoryDbCtx> options) : IDbContextFactory<InventoryDbCtx>
        {
            public InventoryDbCtx CreateDbContext() => new(options);
        }
    }
}
