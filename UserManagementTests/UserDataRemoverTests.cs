using BaseModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using UserManagement.Model;
using UserManagement.Repo;
using UserManagement.Service;

namespace UserManagementTests
{
    /// <summary>Cada sistema apaga só o que é dele; a conta apaga tudo, o Shards incluído, e o usuário por último.</summary>
    [TestClass]
    public class UserDataRemoverTests
    {
        const int Uid = 7;

        readonly List<string> calls = [];
        Mock<IUserRepo> userRepo = null!;
        Mock<IUserHistoricRepo> userHistoric = null!;
        UserDataRemover remover = null!;

        [TestInitialize]
        public void Setup()
        {
            calls.Clear();

            userRepo = new();
            userRepo.Setup(r => r.DeleteAsync(Uid)).Callback(() => calls.Add("user")).Returns(Task.CompletedTask);

            userHistoric = new();
            userHistoric.Setup(r => r.DeleteAllAsync(Uid)).Callback(() => calls.Add("userHistoric")).Returns(Task.CompletedTask);

            remover = CreateRemover("bookshelf", "financial", "inventory", "shards");
        }

        private UserDataRemover CreateRemover(params string[] systems) =>
            new(userRepo.Object, userHistoric.Object, systems.Select(Eraser).ToList());

        private IUserDataEraser Eraser(string system)
        {
            Mock<IUserDataEraser> eraser = new();
            eraser.Setup(e => e.System).Returns(system);
            eraser.Setup(e => e.DeleteAllAsync(Uid)).Callback(() => calls.Add(system)).Returns(Task.CompletedTask);
            return eraser.Object;
        }

        [TestMethod]
        [DataRow(DataDeletionSystems.Bookshelf)]
        [DataRow(DataDeletionSystems.Financial)]
        [DataRow(DataDeletionSystems.Inventory)]
        public async Task DeleteSystem_DeletesOnlyThatSystem(string system)
        {
            await remover.DeleteSystemAsync(Uid, system);

            CollectionAssert.AreEqual(new[] { system }, calls);
        }

        [TestMethod]
        public async Task DeleteSystem_Unknown_Throws()
        {
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => remover.DeleteSystemAsync(Uid, "shards"));
            Assert.AreEqual(0, calls.Count);
        }

        [TestMethod]
        public async Task DeleteSystem_NotRegistered_Throws()
        {
            remover = CreateRemover("financial");

            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => remover.DeleteSystemAsync(Uid, DataDeletionSystems.Bookshelf));
            Assert.AreEqual(0, calls.Count);
        }

        [TestMethod]
        public async Task DeleteAccount_DeletesEverySystem_ShardsIncluded_AndTheUserLast()
        {
            await remover.DeleteAccountAsync(Uid);

            CollectionAssert.AreEqual(new[] { "bookshelf", "financial", "inventory", "shards", "userHistoric", "user" }, calls);
        }

        [TestMethod]
        public async Task DeleteAccount_RunsNewModulesToo()
        {
            remover = CreateRemover("bookshelf", "financial", "inventory", "shards", "novo");

            await remover.DeleteAccountAsync(Uid);

            CollectionAssert.AreEqual(new[] { "bookshelf", "financial", "inventory", "shards", "novo", "userHistoric", "user" }, calls);
        }

        [TestMethod]
        [DataRow("bookshelf")]
        [DataRow("financial")]
        [DataRow("inventory")]
        [DataRow("shards")]
        public async Task DeleteAccount_WithASystemMissing_DeletesNothing(string missing)
        {
            remover = CreateRemover([.. DataDeletionSystems.RequiredForAccount.Where(s => s != missing)]);

            await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => remover.DeleteAccountAsync(Uid));
            Assert.AreEqual(0, calls.Count);
        }
    }
}
