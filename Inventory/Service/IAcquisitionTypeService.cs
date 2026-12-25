using BaseModels;

namespace Inventory.Service
{
    public interface IAcquisitionTypeService
    {
        Task<BaseResp> Get(int uid);
    }
}