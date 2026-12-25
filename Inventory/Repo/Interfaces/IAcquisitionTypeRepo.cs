using Inventory.Model.DTOs;

namespace Inventory.Repo.Interfaces
{
    public interface IAcquisitionTypeRepo
    {
        Task<List<AcquisitionType>?> Get(int uid);

        Task<AcquisitionType?> GetById(int uid, int id);
    }
}