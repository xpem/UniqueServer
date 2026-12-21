using BaseModels.Request;
using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Model.Request.User
{
    public record ReqDataDeletion : ReqBaseModel
    {
        /// <summary>"bookshelf", "financial" e/ou "inventory". Ignorado quando <see cref="DeleteAccount"/> é true.</summary>
        [Required(ErrorMessage = "Systems is required")]
        public required string[] Systems { get; init; }

        /// <summary>Apaga também a conta e os dados de todos os sistemas.</summary>
        public bool DeleteAccount { get; init; }
    }
}
