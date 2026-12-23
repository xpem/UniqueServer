using UserManagementService.Model;

namespace UserManagementService.Repo
{
    public interface IUserRepo
    {
        Task<int> CreateAsync(User user);

        Task<int> UpdateAsync(User user);

        Task<User?> GetByEmailAsync(string email);

        Task<User?> GetByIdAsync(int uid);

        /// <summary>Usuários cujo email contém o trecho, sem diferenciar maiúsculas.</summary>
        Task<List<User>> SearchByEmailAsync(string emailPart);

        Task DeleteAsync(int uid);
    }
}