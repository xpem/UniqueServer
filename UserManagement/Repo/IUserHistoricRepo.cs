using UserManagement.Model;

namespace UserManagement.Repo
{
    public interface IUserHistoricRepo
    {
        Task<int> AddAsync(UserHistoric userHistoric);

        Task DeleteAllAsync(int uid);
    }
}