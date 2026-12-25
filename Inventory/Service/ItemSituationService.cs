using BaseModels;
using Inventory.Service;
using Inventory.Model.DTOs;
using Inventory.Model.Res.Item;
using Inventory.Repo.Interfaces;

namespace Inventory.Service
{
    public class ItemSituationService(IItemSituationRepo itemSituationRepo) : IItemSituationService
    {
        public async Task<BaseResp> Get(int uid)
        {
            List<ItemSituation>? itemSituations = await itemSituationRepo.Get(uid);

            return new BaseResp(BuildItemSituation(itemSituations));
        }

        public static List<ResItemSituation> BuildItemSituation(List<ItemSituation>? itemSituations)
        {
            List<ResItemSituation> resItemSituations = [];

            if (itemSituations != null && itemSituations.Count > 0)
                foreach (ItemSituation itemSituation in itemSituations)
                    resItemSituations.Add(
                        new()
                        {
                            Id = itemSituation.Id,
                            Name = itemSituation.Name,
                            Sequence = itemSituation.Sequence,
                            SystemDefault = itemSituation.SystemDefault,
                            Type = itemSituation.Type,
                        });

            return resItemSituations;
        }
    }
}
