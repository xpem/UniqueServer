using BaseModels;
using Inventory.Model.DTOs;

namespace Inventory.Service
{
    public interface ISubCategoryHistoricService
    {
        Task<int> AddAsync(SubCategoryHistoric subCategoryHistoric);
        Task BuildAndCreateSubCategoryUpdateHistoricAsync(SubCategory oldSubCategory, SubCategory newSubCategory, int userId);
        Task<BaseResp> GetBySubCategoryIdAsync(int subCategoryId, int uid);
    }
}
