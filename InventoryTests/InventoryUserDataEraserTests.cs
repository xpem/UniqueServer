using Inventory.Repo.Interfaces;
using Inventory.Service;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace InventoryTests
{
    [TestClass]
    public class InventoryUserDataEraserTests
    {
        [TestMethod]
        public async Task DeleteAll_DeletesIdentificationsAndInventory()
        {
            List<string> calls = [];
            Mock<IItemIdentificationRepo> identificationRepo = new();
            identificationRepo.Setup(r => r.GetPhotoNamesAsync(7)).ReturnsAsync([]);
            identificationRepo.Setup(r => r.DeleteAllAsync(7)).Callback(() => calls.Add("identification")).Returns(Task.CompletedTask);
            Mock<IInventoryDataRepo> inventoryRepo = new();
            inventoryRepo.Setup(r => r.GetImageNamesAsync(7)).ReturnsAsync([]);
            inventoryRepo.Setup(r => r.DeleteAllAsync(7)).Callback(() => calls.Add("inventory")).Returns(Task.CompletedTask);

            InventoryUserDataEraser eraser = new(
                new IdentificationDataRemover(identificationRepo.Object, new IdentificationPhotoStore(Path.GetTempPath())),
                new InventoryDataRemover(inventoryRepo.Object, Path.GetTempPath()));
            await eraser.DeleteAllAsync(7);

            Assert.AreEqual("inventory", eraser.System);
            CollectionAssert.AreEqual(new[] { "identification", "inventory" }, calls);
        }
    }
}
