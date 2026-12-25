using Bookshelf.Service;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace BookshelfTests
{
    [TestClass]
    public class BookshelfUserDataEraserTests
    {
        [TestMethod]
        public async Task DeleteAll_DeletesHistoricAndBooks()
        {
            List<string> calls = [];
            Mock<IBookHistoricService> historic = new();
            historic.Setup(r => r.DeleteAllAsync(7)).Callback(() => calls.Add("bookHistoric")).ReturnsAsync(0);
            Mock<IBookService> books = new();
            books.Setup(r => r.DeleteAllAsync(7)).Callback(() => calls.Add("books")).ReturnsAsync(0);

            BookshelfUserDataEraser eraser = new(historic.Object, books.Object);
            await eraser.DeleteAllAsync(7);

            Assert.AreEqual("bookshelf", eraser.System);
            CollectionAssert.AreEqual(new[] { "bookHistoric", "books" }, calls);
        }
    }
}
