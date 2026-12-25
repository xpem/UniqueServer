using BaseModels;

namespace Inventory.Service
{
    public interface IItemSituationService
    {
        Task<BaseResp> Get(int uid);
    }
}