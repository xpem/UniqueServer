using BaseModels;
using Inventory.Model.DTOs;

namespace Inventory.Service
{
    public interface IItemHistoricService
    {
        Task<int> AddAsync(ItemHistoric itemHistoric);
        Task AddRangeAsync(List<ItemHistoric> itemHistorics);
        Task BuildAndCreateItemUpdateHistoricAsync(Item oldItem, Item newItem);
        Task<BaseResp> GetByItemIdAsync(int itemId, int uid);
    }
}
