using BaseModels;

namespace Bookshelf.Service
{
    public class BookshelfUserDataEraser(IBookHistoricService bookHistoricService, IBookService bookService) : IUserDataEraser
    {
        public string System => "bookshelf";

        public async Task DeleteAllAsync(int uid)
        {
            await bookHistoricService.DeleteAllAsync(uid);
            await bookService.DeleteAllAsync(uid);
        }
    }
}
