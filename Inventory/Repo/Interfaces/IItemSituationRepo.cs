using Inventory.Model.DTOs;

namespace Inventory.Repo.Interfaces
{
    public interface IItemSituationRepo
    {
        Task<List<ItemSituation>?> Get(int uid);

        Task<ItemSituation?> GetById(int uid, int id);
    }
}