using BookshelfServices;
using FinancialService.Repo;
using InventoryRepos.Interfaces;
using InventoryServices.Service;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using Shards.Repo;
using UserManagementService.Model;
using UserManagementService.Repo;
using UserManagementService.Service;

namespace UserManagementRepoTests
{
    /// <summary>Cada sistema apaga só o que é dele; a conta apaga tudo, o Shards incluído, e o usuário por último.</summary>
    [TestClass]
    public class UserDataRemoverTests
    {
        const int Uid = 7;

        readonly List<string> calls = [];
        UserDataRemover remover = null!;

        [TestInitialize]
        public void Setup()
        {
            calls.Clear();

            Mock<IUserRepo> userRepo = new();
            userRepo.Setup(r => r.DeleteAsync(Uid)).Callback(() => calls.Add("user")).Returns(Task.CompletedTask);

            Mock<IUserHistoricRepo> userHistoric = new();
            userHistoric.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("userHistoric")).Returns(Task.CompletedTask);

            Mock<IBookService> books = new();
            books.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("books")).ReturnsAsync(0);

            Mock<IBookHistoricService> bookHistoric = new();
            bookHistoric.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("bookHistoric")).ReturnsAsync(0);

            Mock<IFinancialDataRepo> financial = new();
            financial.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("financial")).Returns(Task.CompletedTask);

            Mock<IShardsDataRepo> shards = new();
            shards.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("shards")).Returns(Task.CompletedTask);

            Mock<IInventoryDataRepo> inventoryRepo = new();
            inventoryRepo.Setup(r => r.GetImageNamesAsync(Uid)).ReturnsAsync([]);
            inventoryRepo.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("inventory")).Returns(Task.CompletedTask);

            Mock<IItemIdentificationRepo> identificationRepo = new();
            identificationRepo.Setup(r => r.GetPhotoNamesAsync(Uid)).ReturnsAsync([]);
            identificationRepo.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("identification")).Returns(Task.CompletedTask);
            IdentificationDataRemover identification = new(identificationRepo.Object, new IdentificationPhotoStore(Path.GetTempPath()));

            remover = new UserDataRemover(userRepo.Object, userHistoric.Object, books.Object, bookHistoric.Object,
                identification, new InventoryDataRemover(inventoryRepo.Object, Path.GetTempPath()),
                financial.Object, shards.Object);
        }

        [TestMethod]
        public async Task DeleteSystem_Bookshelf_DeletesOnlyBooks()
        {
            await remover.DeleteSystemAsync(Uid, DataDeletionSystems.Bookshelf);

            CollectionAssert.AreEqual(new[] { "bookHistoric", "books" }, calls);
        }

        [TestMethod]
        public async Task DeleteSystem_Financial_DeletesOnlyFinancial()
        {
            await remover.DeleteSystemAsync(Uid, DataDeletionSystems.Financial);

            CollectionAssert.AreEqual(new[] { "financial" }, calls);
        }

        [TestMethod]
        public async Task DeleteSystem_Inventory_DeletesIdentificationsAndInventory()
        {
            await remover.DeleteSystemAsync(Uid, DataDeletionSystems.Inventory);

            CollectionAssert.AreEqual(new[] { "identification", "inventory" }, calls);
        }

        [TestMethod]
        public async Task DeleteSystem_Unknown_Throws()
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => remover.DeleteSystemAsync(Uid, "shards"));
            Assert.AreEqual(0, calls.Count);
        }

        [TestMethod]
        public async Task DeleteAccount_DeletesEverySystem_ShardsIncluded_AndTheUserLast()
        {
            await remover.DeleteAccountAsync(Uid);

            CollectionAssert.AreEqual(
                new[] { "bookHistoric", "books", "financial", "identification", "inventory", "shards", "userHistoric", "user" }, calls);
        }
    }
}
