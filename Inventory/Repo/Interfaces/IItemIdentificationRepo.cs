using Inventory.Model.DTOs;

namespace Inventory.Repo.Interfaces
{
    public interface IItemIdentificationRepo
    {
        /// <summary>Grava e preenche o Id do registro.</summary>
        Task CreateAsync(ItemIdentification identification);

        Task<ItemIdentification?> GetByIdAsync(int uid, int id);

        Task UpdateAsync(ItemIdentification identification);

        /// <summary>Tentativas do usuário a partir de um momento, para o limite diário.</summary>
        Task<int> CountSinceAsync(int uid, DateTime since);

        Task<List<string>> GetPhotoNamesAsync(int uid);

        Task DeleteAllAsync(int uid);
    }
}
