using BaseModels;
using Bookshelf.Model;
using Bookshelf.Model.Request;
using Bookshelf.Model.Response;
using Bookshelf.Repo;

namespace Bookshelf.Service
{
    public class BookService(IBookHistoricService bookHistoricBLL, IBookRepo bookRepo) : IBookService
    {
        readonly int pageSize = 50;

        public async Task<BaseResp> CreateAsync(ReqBook reqBook, int uid)
        {
            //BookshelfDbContextDAL.BookshelfInitializeDB ini = new BookshelfInitializeDB(bookshelfDbContext);
            //ini.CreateInitialValues();

            string? validateError = reqBook.Validate();

            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            // -----------------------------------------------------------------------
            // UPSERT BY BookId: If provided, use GUID-based deduplication
            // -----------------------------------------------------------------------
            Guid? bookId = reqBook.BookId is not null && reqBook.BookId.Value != Guid.Empty
                ? reqBook.BookId.Value
                : null;

            if (bookId is not null)
            {
                var existing = await bookRepo.FindByBookIdAsync(bookId.Value, uid);
                if (existing is not null)
                {
                    // Update mutable fields
                    existing.Title = reqBook.Title;
                    existing.Subtitle = reqBook.Subtitle;
                    existing.Authors = reqBook.Authors;
                    existing.Volume = reqBook.Volume;
                    existing.Pages = reqBook.Pages;
                    existing.Year = reqBook.Year;
                    existing.Status = reqBook.Status;
                    existing.Score = reqBook.Score;
                    existing.Comment = reqBook.Comment;
                    existing.Genre = reqBook.Genre;
                    existing.Isbn = reqBook.Isbn;
                    existing.Cover = reqBook.Cover;
                    existing.GoogleId = reqBook.GoogleId;
                    existing.UpdatedAt = DateTime.UtcNow;

                    await bookRepo.UpdateAsync(existing);

                    return new BaseResp(new ResBook
                    {
                        Id = existing.Id,
                        BookId = existing.BookId,
                        Title = existing.Title,
                        Subtitle = existing.Subtitle,
                        Authors = existing.Authors,
                        Volume = existing.Volume,
                        Pages = existing.Pages,
                        Year = existing.Year,
                        Status = existing.Status,
                        Genre = existing.Genre,
                        Isbn = existing.Isbn,
                        Cover = existing.Cover,
                        GoogleId = existing.GoogleId,
                        Score = existing.Score,
                        Comment = existing.Comment,
                        CreatedAt = existing.CreatedAt,
                        UpdatedAt = existing.UpdatedAt,
                        Inactive = existing.Inactive
                    });
                }
            }

            Book book = new()
            {
                Cover = reqBook.Cover,
                Title = reqBook.Title,
                Subtitle = reqBook.Subtitle,
                Authors = reqBook.Authors,
                Volume = reqBook.Volume,
                Pages = reqBook.Pages,
                Year = reqBook.Year,
                Status = reqBook.Status,
                Score = reqBook.Score,
                Comment = reqBook.Comment,
                Genre = reqBook.Genre,
                Isbn = reqBook.Isbn,
                GoogleId = reqBook.GoogleId,
                Inactive = false,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                UserId = uid,
                BookId = bookId ?? Guid.NewGuid(),
            };

            string? existingBookMessage = await ValidateExistingBookAsync(book);

            if (existingBookMessage != null)
                return new BaseResp(ErrorCode.ExistingObject, existingBookMessage);

            await bookRepo.CreateAsync(book);

            BookHistoric bookHistoric = new()
            {
                BookId = book.Id,
                BookHistoricTypeId = 1,
                UserId = book.UserId,
                CreatedAt = DateTime.UtcNow
            };

            await bookHistoricBLL.AddAsync(bookHistoric);

            Bookshelf.Model.Response.ResBook resBook = new()
            {
                Id = book.Id,
                BookId = book.BookId,
                Title = book.Title,
                Subtitle = book.Subtitle,
                Authors = book.Authors,
                Volume = book.Volume,
                Pages = book.Pages,
                Year = book.Year,
                Status = book.Status,
                Genre = book.Genre,
                Isbn = book.Isbn,
                Cover = book.Cover,
                GoogleId = book.GoogleId,
                Score = book.Score,
                Comment = book.Comment,
                CreatedAt = book.CreatedAt,
                UpdatedAt = book.UpdatedAt,
                Inactive = book.Inactive
            };

            return new BaseResp(resBook);
        }

        public async Task<BaseResp> UpdateAsync(ReqBook reqBook, int bookId, int uid)
        {
            string? validateError = reqBook.Validate();

            if (!string.IsNullOrEmpty(validateError))
                return new BaseResp(ErrorCode.InvalidObject, validateError);

            if ((await bookRepo.GetBookByTitleWithNotEqualIdAsync(reqBook.Title, uid, bookId) != null))
                return new BaseResp(ErrorCode.ExistingIndex, "Already exist a book with this title");

            Book? oldBook = await bookRepo.GetBookByIdAsync(bookId, uid);

            if (oldBook == null)
                return new BaseResp(ErrorCode.InvalidId, "Invalid Book id");

            Book? newBook = new()
            {
                Title = reqBook.Title,
                Subtitle = reqBook.Subtitle,
                Authors = reqBook.Authors,
                Volume = reqBook.Volume,
                Pages = reqBook.Pages,
                Year = reqBook.Year,
                Status = reqBook.Status,
                Genre = reqBook.Genre,
                Isbn = reqBook.Isbn,
                Cover = reqBook.Cover,
                GoogleId = reqBook.GoogleId,
                Score = reqBook.Score,
                Comment = reqBook.Comment,
                Inactive = oldBook.Inactive,
                CreatedAt = oldBook.CreatedAt,
                UserId = oldBook.UserId,
                UpdatedAt = oldBook.UpdatedAt,
                Id = oldBook.Id,
                // Never overwritten once set; records without it adopt the client's identifier
                BookId = oldBook.BookId ?? (reqBook.BookId == Guid.Empty ? null : reqBook.BookId)
            };

            bool hasHistoricChanges = NewBookHasChanges(oldBook, newBook);

            // Cover and GoogleId are saved but have no historic field: an entry for them would be empty
            if (hasHistoricChanges || oldBook.Cover != newBook.Cover || oldBook.GoogleId != newBook.GoogleId)
            {
                newBook.UpdatedAt = DateTime.UtcNow;

                await bookRepo.UpdateAsync(newBook);

                //alternativa
                //await bookshelfDbContext.Book.Where(a => a.Id == bookId).ExecuteUpdateAsync(
                //     b => b.SetProperty(c => c.Title, reqBook.Title)
                //     .SetProperty(c => c.Subtitle, reqBook.Subtitle)
                //     );

                if (hasHistoricChanges)
                    await bookHistoricBLL.BuildAndCreateBookUpdateHistoricAsync(oldBook, newBook);
            }

            Bookshelf.Model.Response.ResBook resBook = new()
            {
                Id = newBook.Id,
                BookId = newBook.BookId,
                Title = newBook.Title,
                Subtitle = newBook.Subtitle,
                Authors = newBook.Authors,
                Volume = newBook.Volume,
                Pages = newBook.Pages,
                Year = newBook.Year,
                Status = newBook.Status,
                Genre = newBook.Genre,
                Isbn = newBook.Isbn,
                Cover = newBook.Cover,
                GoogleId = newBook.GoogleId,
                Score = newBook.Score,
                Comment = newBook.Comment,
                CreatedAt = newBook.CreatedAt,
                UpdatedAt = newBook.UpdatedAt,
                Inactive = newBook.Inactive
            };

            return new BaseResp(resBook);
        }

        public async Task<int> DeleteAllAsync(int uid) => await bookRepo.DeleteAllAsync(uid);

        public async Task<BaseResp> InactivateAsync(int bookId, int uid)
        {
            if (bookId < 0)
                return new BaseResp(ErrorCode.InvalidId, "Invalid Book id");

            Book? oldBook = await bookRepo.GetBookByIdAsync(bookId, uid);

            if (oldBook == null)
                return new BaseResp(ErrorCode.InvalidId, "Invalid Book id");

            if (oldBook.Inactive == false)
            {
                await bookRepo.InactivateAsync(bookId, uid);

                BookHistoric bookHistoric = new()
                {
                    BookId = oldBook.Id,
                    BookHistoricTypeId = 4,
                    UserId = oldBook.UserId,
                    CreatedAt = DateTime.UtcNow
                };

                await bookHistoricBLL.AddAsync(bookHistoric);
            }

            return new BaseResp(true);
        }

        public async Task<BaseResp> GetByUpdatedAtAsync(DateTime updatedAt, int page, int uid)
        {
            if (page <= 0)
                return new BaseResp(ErrorCode.InvalidPage, "Invalid page");

            List<Book> books = await bookRepo.GetBooksAfterUpdatedAtAsync(updatedAt, page, pageSize, uid);

            List<ResBook> resBooks = [];

            foreach (Book? book in books)
            {
                resBooks.Add(new ResBook()
                {
                    Id = book.Id,
                    BookId = book.BookId,
                    Cover = book.Cover,
                    Title = book.Title,
                    Subtitle = book.Subtitle,
                    Authors = book.Authors,
                    Volume = book.Volume,
                    Pages = book.Pages,
                    Year = book.Year,
                    Status = book.Status,
                    Score = book.Score,
                    Comment = book.Comment,
                    Genre = book.Genre,
                    Isbn = book.Isbn,
                    GoogleId = book.GoogleId,
                    Inactive = book.Inactive,
                    CreatedAt = book.CreatedAt,
                    UpdatedAt = book.UpdatedAt
                });
            }

            return new BaseResp(resBooks);
        }

        protected async Task<string?> ValidateExistingBookAsync(Book book)
        {
            Book? bookResp = await bookRepo.GetBookByTitleAsync(book.Title, book.UserId);

            if (bookResp != null)
                return "A book with this title has already been added";

            return null;
        }

        protected static bool NewBookHasChanges(Book oldBook, Book newBook)
        {
            if (oldBook.Title != newBook.Title)
                return true;

            if (oldBook.Subtitle != newBook.Subtitle)
                return true;

            if (oldBook.Authors != newBook.Authors)
                return true;

            if (oldBook.Volume != newBook.Volume)
                return true;

            if (oldBook.Pages != newBook.Pages)
                return true;

            if (oldBook.Year != newBook.Year)
                return true;

            if (oldBook.Status != newBook.Status)
                return true;

            if (oldBook.Score != newBook.Score)
                return true;

            if (oldBook.Comment != newBook.Comment)
                return true;

            if (oldBook.Genre != newBook.Genre)
                return true;

            if (oldBook.Isbn != newBook.Isbn)
                return true;

            return false;
        }
    }
}
