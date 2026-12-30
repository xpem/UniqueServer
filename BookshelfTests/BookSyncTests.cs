using Bookshelf.Model;
using Bookshelf.Model.Request;
using Bookshelf.Repo;
using Bookshelf.Service;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BookshelfTests
{
    /// <summary>
    /// Server behavior the app synchronization depends on.
    /// </summary>
    [TestClass]
    public class BookSyncTests
    {
        private sealed class Factory(DbContextOptions<BookshelfDbCtx> options) : IDbContextFactory<BookshelfDbCtx>
        {
            public BookshelfDbCtx CreateDbContext() => new(options);
        }

        private readonly Factory factory = new(new DbContextOptionsBuilder<BookshelfDbCtx>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        private BookRepo Repo() => new(factory);

        private BookService Service() => new(new BookHistoricService(new BookHistoricRepo(factory)), Repo());

        private static Book NewBook(int id, Guid? bookId, DateTime updatedAt) => new()
        {
            Id = id,
            BookId = bookId,
            UserId = 1,
            Title = $"Book {id}",
            Authors = "Author",
            Status = 1,
            CreatedAt = updatedAt,
            UpdatedAt = updatedAt
        };

        [TestMethod]
        public async Task Update_KeepsStoredBookId()
        {
            Guid stored = Guid.NewGuid();
            await Repo().CreateAsync(NewBook(1, stored, DateTime.UtcNow));

            foreach (Guid? sent in new Guid?[] { null, Guid.Empty, Guid.NewGuid() })
            {
                await Service().UpdateAsync(new ReqBook { Title = $"Edited {sent}", Authors = "Author", Status = 1, BookId = sent }, 1, 1);

                Book? result = await Repo().GetBookByIdAsync(1, 1);
                Assert.AreEqual($"Edited {sent}", result!.Title);
                Assert.AreEqual(stored, result.BookId);
            }
        }

        [TestMethod]
        public async Task Update_WithoutStoredBookId_AdoptsTheClientOne()
        {
            Guid sent = Guid.NewGuid();
            await Repo().CreateAsync(NewBook(1, null, DateTime.UtcNow));

            await Service().UpdateAsync(new ReqBook { Title = "Edited", Authors = "Author", Status = 1, BookId = sent }, 1, 1);

            Assert.AreEqual(sent, (await Repo().GetBookByIdAsync(1, 1))!.BookId);
        }

        [TestMethod]
        [DataRow("https://example.com/new.jpg", null, true)]
        [DataRow(null, "google-1", true)]
        [DataRow(null, null, false)]
        public async Task Update_CoverOrGoogleIdOnly_IsSavedWithoutHistoric(string? cover, string? googleId, bool saved)
        {
            DateTime before = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            await Repo().CreateAsync(NewBook(1, Guid.NewGuid(), before));

            await Service().UpdateAsync(new ReqBook { Title = "Book 1", Authors = "Author", Status = 1, Cover = cover, GoogleId = googleId }, 1, 1);

            Book? result = await Repo().GetBookByIdAsync(1, 1);
            Assert.AreEqual(cover, result!.Cover);
            Assert.AreEqual(googleId, result.GoogleId);
            Assert.AreEqual(saved, result.UpdatedAt > before);

            using var db = factory.CreateDbContext();
            Assert.AreEqual(0, await db.BookHistoric.CountAsync());
        }

        [TestMethod]
        public async Task Update_CoverAndTitle_CreatesHistoric()
        {
            await Repo().CreateAsync(NewBook(1, Guid.NewGuid(), DateTime.UtcNow));

            await Service().UpdateAsync(new ReqBook { Title = "Edited", Authors = "Author", Status = 1, Cover = "https://example.com/new.jpg" }, 1, 1);

            using var db = factory.CreateDbContext();
            Assert.AreEqual(1, await db.BookHistoric.CountAsync());
        }

        [TestMethod]
        public async Task GetAfterUpdatedAt_PagesAreOrdered()
        {
            DateTime start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            // Higher ids are older, and every pair shares the same timestamp
            for (int id = 1; id <= 120; id++)
                await Repo().CreateAsync(NewBook(id, Guid.NewGuid(), start.AddMinutes(200 - id / 2)));

            List<Book> all = [];
            for (int page = 1; page <= 3; page++)
                all.AddRange(await Repo().GetBooksAfterUpdatedAtAsync(start, page, 50, 1));

            CollectionAssert.AreEqual(
                all.OrderBy(x => x.UpdatedAt).ThenBy(x => x.Id).Select(x => x.Id).ToList(),
                all.Select(x => x.Id).ToList());
            Assert.AreEqual(120, all.Select(x => x.Id).Distinct().Count());
        }
    }
}
