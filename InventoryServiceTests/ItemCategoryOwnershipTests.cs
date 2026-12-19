using BaseModels;
using InventoryModels.DTOs;
using InventoryModels.Req;
using InventoryRepos.Interfaces;
using InventoryServices.Service;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace InventoryServicesTests
{
    // categoria 1 e subcategoria 1 são do usuário; as de número 9 não são dele
    [TestClass]
    public class ItemCategoryOwnershipTests
    {
        private readonly Mock<IItemRepo> _itemRepo = new();

        private ItemService BuildService()
        {
            Mock<ICategoryRepo> categories = new();
            categories.Setup(x => x.GetByIdAsync(1, 1)).ReturnsAsync(new Category { Id = 1, Name = "Casa", Color = "#fff", CreatedAt = DateTime.Now });
            Mock<ISubCategoryRepo> subCategories = new();
            subCategories.Setup(x => x.GetById(1, 1)).ReturnsAsync(new SubCategory { Id = 1, CategoryId = 1, Name = "Sala", CreatedAt = DateTime.Now });
            _itemRepo.Setup(x => x.Create(It.IsAny<Item>())).Returns(1);
            _itemRepo.Setup(x => x.Update(It.IsAny<Item>())).Returns(1);
            _itemRepo.Setup(x => x.CreateBulk(It.IsAny<List<Item>>())).Returns((List<Item> items) => items.Count);

            return new ItemService(Mock.Of<IItemSituationRepo>(), categories.Object, subCategories.Object,
                Mock.Of<IAcquisitionTypeRepo>(), _itemRepo.Object, Mock.Of<IItemHistoricService>());
        }

        private static Item Stored(int id, int categoryId, int? subCategoryId) => new()
        {
            Id = id, UserId = 1, Name = "Item", CategoryId = categoryId, SubCategoryId = subCategoryId, ItemSituationId = 1, AcquisitionTypeId = 1,
            AcquisitionDate = new DateOnly(2026, 1, 1), CreatedAt = DateTime.Now, UpdatedAt = DateTime.Now,
        };

        private static ReqItem Req(int categoryId, int? subCategoryId) => new()
        {
            Name = "Item", AcquisitionDate = new DateOnly(2026, 1, 1), SituationId = 1, AcquisitionType = 1,
            Category = new() { CategoryId = categoryId, SubCategoryId = subCategoryId },
        };

        [TestMethod]
        [DataRow(1, null, true)]
        [DataRow(1, 1, true)]
        [DataRow(9, null, false)]
        [DataRow(1, 9, false)]
        public async Task Create_Accepts_Only_Categories_Available_To_The_User(int categoryId, int? subCategoryId, bool accepted)
        {
            ItemService service = BuildService();
            _itemRepo.Setup(x => x.GetById(1, 0)).ReturnsAsync(Stored(0, categoryId, subCategoryId));

            BaseResp resp = await service.CreateItem(Req(categoryId, subCategoryId), 1);

            Assert.AreEqual(accepted, resp.Success);
            _itemRepo.Verify(x => x.Create(It.IsAny<Item>()), accepted ? Times.Once : Times.Never);
        }

        [TestMethod]
        [DataRow(1, true)]
        [DataRow(9, false)]
        public async Task CreateBulk_Accepts_Only_Categories_Available_To_The_User(int categoryId, bool accepted)
        {
            BaseResp resp = await BuildService().CreateItemBulk(new ReqItemBulk
            {
                Name = "Item", AcquisitionDate = new DateOnly(2026, 1, 1), SituationId = 1, AcquisitionType = 1,
                Category = new() { CategoryId = categoryId }, Quantity = 2,
            }, 1);

            Assert.AreEqual(accepted, resp.Success);
        }

        [TestMethod]
        [DataRow(1, 1, 9, null, false)] // troca para a categoria de outra pessoa
        [DataRow(1, 1, 1, 9, false)]
        [DataRow(9, 9, 9, 9, true)]     // já era assim: continua editável
        [DataRow(9, 9, 1, 1, true)]     // corrige para uma categoria própria
        public async Task Update_Validates_Only_What_Changed(int oldCategory, int oldSub, int newCategory, int? newSub, bool accepted)
        {
            ItemService service = BuildService();
            _itemRepo.Setup(x => x.GetById(1, 5)).ReturnsAsync(Stored(5, oldCategory, oldSub));

            BaseResp resp = await service.UpdateItem(Req(newCategory, newSub), 1, 5);

            Assert.AreEqual(accepted, resp.Success);
            _itemRepo.Verify(x => x.Update(It.IsAny<Item>()), accepted ? Times.Once : Times.Never);
        }
    }
}
