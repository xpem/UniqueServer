using BaseModels.Request;
using System.ComponentModel.DataAnnotations;

namespace UserManagementService.Model.Request.User
{
    public record ReqTestUsersDeletion : ReqBaseModel
    {
        /// <summary>Emails exatos das contas a excluir.</summary>
        [Required(ErrorMessage = "Emails is required")]
        public required string[] Emails { get; init; }
    }
}
