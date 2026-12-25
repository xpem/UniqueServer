using System.ComponentModel.DataAnnotations;

namespace Inventory.Model.DTOs
{
    public class CategoryHistoricItemField
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public required string Name { get; set; }
    }
}
