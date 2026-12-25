using System.ComponentModel.DataAnnotations;

namespace Bookshelf.Model
{
    public class BookHistoricType
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public required string Name { get; set; }
    }
}
