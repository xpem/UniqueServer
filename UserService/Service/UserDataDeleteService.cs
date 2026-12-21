using BaseModels;
using UserManagementService.Model;
using UserManagementService.Model.Request.User;

namespace UserManagementService.Service
{
    /// <summary>Exclusão imediata pelo formulário antigo (email e senha). O pedido por link de email usa <see cref="DataDeletionRequestService"/>.</summary>
    public class UserDataDeleteService(IUserService userService, IUserDataRemover userDataRemover) : IUserDataDeleteService
    {
        public async Task<BaseResp> DeleteAsync(ReqUserDataExclusion reqUserDataExclusion)
        {
            string? validateError = reqUserDataExclusion.Validate();
            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            User? userResp = await userService.VerifyPasswordAsync(reqUserDataExclusion.Email, reqUserDataExclusion.Password);

            if (userResp is null) return new BaseResp(ErrorCode.InvalidUserPasswordLogin, "User/Password incorrect");

            if (reqUserDataExclusion.UserAccount is not null)
            {
                await userDataRemover.DeleteAccountAsync(userResp.Id);
            }
            else if (reqUserDataExclusion.UserDataBookshelf is not null)
            {
                await userDataRemover.DeleteSystemAsync(userResp.Id, DataDeletionSystems.Bookshelf);
            }
            else throw new Exception("Invalid request");

            return new BaseResp(null);
        }
    }
}
