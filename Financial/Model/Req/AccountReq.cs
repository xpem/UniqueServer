using Financial.Model.DTO;
using System.ComponentModel.DataAnnotations;

namespace Financial.Model.Req
{
    public record AccountReq : BaseReq
    {
        public int? Id { get; set; }

        public DateTime UpdatedAt { get; set; }

        [Required]
        [StringLength(100, MinimumLength = 1)]
        public required string Name { get; set; }

        public AccountType Type { get; set; }

        [StringLength(100)]
        public string? BankName { get; set; }

        public bool IncludeInGeneralBalance { get; set; } = true;

        public bool Inactive { get; set; }

        public Guid? AccountId { get; set; }
    }
}
