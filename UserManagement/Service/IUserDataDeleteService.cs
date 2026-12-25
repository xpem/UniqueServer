using BaseModels;
using UserManagement.Model.Request.User;

namespace UserManagement.Service
{
    public interface IUserDataDeleteService
    {
        Task<BaseResp> DeleteAsync(ReqUserDataExclusion reqUserDataExclusion);
    }
}