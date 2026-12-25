using BaseModels;
using Inventory.Service;
using Inventory.Model.DTOs;
using Inventory.Model.Res;
using Inventory.Repo.Interfaces;

namespace Inventory.Service
{
    public class AcquisitionTypeService(IAcquisitionTypeRepo acquisitionTypeDAL) : IAcquisitionTypeService
    {
        public async Task<BaseResp> Get(int uid)
        {
            List<AcquisitionType>? acquisitionTypes = await acquisitionTypeDAL.Get(uid);

            return new BaseResp(BuildResAcquisitionType(acquisitionTypes));
        }

        public static List<ResAcquisitionType> BuildResAcquisitionType(List<AcquisitionType>? acquisitionTypes)
        {
            List<ResAcquisitionType> resAcquisitionTypes = [];
            if (acquisitionTypes != null && acquisitionTypes.Count > 0)
                foreach (AcquisitionType acquisitionType in acquisitionTypes)
                    resAcquisitionTypes.Add(
                        new()
                        {
                            Id = acquisitionType.Id,
                            Name = acquisitionType.Name,
                            Sequence = acquisitionType.Sequence,
                            SystemDefault = acquisitionType.SystemDefault,
                        });

            return resAcquisitionTypes;
        }
    }
}
