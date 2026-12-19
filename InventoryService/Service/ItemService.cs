using BaseModels;
using InventoryBLL;
using InventoryModels.DTOs;
using InventoryModels.Req;
using InventoryModels.Res;
using InventoryModels.Res.Item;
using InventoryRepos.Interfaces;

namespace InventoryServices.Service
{
    public class ItemService(IItemSituationRepo itemSituationRepo, ICategoryRepo categoryDAL,
        ISubCategoryRepo subCategoryDAL, IAcquisitionTypeRepo acquisitionTypeRepo,
        IItemRepo itemRepo, IItemHistoricService itemHistoricService) : IItemService
    {
        readonly int pageSize = 20;

        public async Task<BaseResp> CreateItem(ReqItem reqItem, int uid)
        {
            try
            {
                string? validateError = reqItem.Validate();
                if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

                string? parentValidateError = await ValidateParentItemAsync(uid, reqItem.ParentItemId, null);
                if (!string.IsNullOrEmpty(parentValidateError)) return new BaseResp(ErrorCode.InvalidObject, parentValidateError);

                string? categoryValidateError = await ValidateCategoryAsync(uid, reqItem.Category, null);
                if (!string.IsNullOrEmpty(categoryValidateError)) return new BaseResp(ErrorCode.InvalidObject, categoryValidateError);

                Item item = new()
                {
                    AcquisitionDate = reqItem.AcquisitionDate,
                    AcquisitionTypeId = reqItem.AcquisitionType,
                    CategoryId = reqItem.Category.CategoryId,
                    CreatedAt = DateTime.UtcNow,
                    ItemSituationId = reqItem.SituationId,
                    Name = reqItem.Name,
                    UpdatedAt = DateTime.UtcNow,
                    UserId = uid,
                    Comment = reqItem.Comment,
                    PurchaseStore = reqItem.PurchaseStore,
                    PurchaseValue = reqItem.PurchaseValue,
                    ResaleValue = reqItem.ResaleValue,
                    SubCategoryId = reqItem.Category.SubCategoryId,
                    TechnicalDescription = reqItem.TechnicalDescription,
                    WithdrawalDate = reqItem.WithdrawalDate,
                    ParentItemId = reqItem.ParentItemId,
                };

                try
                {
                    int resp = itemRepo.Create(item);

                    if (resp == 1)
                    {
                        Item? createdCompleteItem = await itemRepo.GetById(uid, item.Id);

                        if (createdCompleteItem != null)
                        {
                            await itemHistoricService.AddAsync(new ItemHistoric
                            {
                                ItemId = createdCompleteItem.Id,
                                ItemHistoricTypeId = 1,
                                UserId = uid,
                                CreatedAt = DateTime.UtcNow
                            });

                            ResItem? resItem = BuildResItem(createdCompleteItem);

                            return new BaseResp(resItem);
                        }
                        else throw new Exception($"N�o foi possivel recuperar o item de id: {item.Id}");
                    }
                    else
                        return new BaseResp(ErrorCode.ErrorCreatingObject, "N�o foi possivel adicionar.");
                }
                catch (Exception ex) { throw ex; }
            }
            catch (Exception) { throw; }
        }

        //public BaseResponse ItemConfigs(int uid)
        //{
        //    try
        //    {
        //        var situations = itemSituationDAL.Get(uid);
        //        var categories = categoryDAL.Get(uid);
        //        var acquisitionTypes = acquisitionTypeDAL.Get(uid);
        //        ResItemConfigs itemConfigs = new()
        //        {
        //            ItemSituations = situations,
        //            Categories = categories,
        //            AcquisitionTypes = acquisitionTypes,
        //        };
        //        return new BaseResponse(itemConfigs);
        //    }
        //    catch (Exception) { throw; }
        //}

        public async Task<BaseResp> CreateItemBulk(ReqItemBulk reqItemBulk, int uid)
        {
            string? validateError = reqItemBulk.Validate();
            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            string? categoryValidateError = await ValidateCategoryAsync(uid, reqItemBulk.Category, null);
            if (!string.IsNullOrEmpty(categoryValidateError)) return new BaseResp(ErrorCode.InvalidObject, categoryValidateError);

            var now = DateTime.UtcNow;
            var items = Enumerable.Range(0, reqItemBulk.Quantity).Select(_ => new Item
            {
                AcquisitionDate = reqItemBulk.AcquisitionDate,
                AcquisitionTypeId = reqItemBulk.AcquisitionType,
                CategoryId = reqItemBulk.Category.CategoryId,
                CreatedAt = now,
                ItemSituationId = reqItemBulk.SituationId,
                Name = reqItemBulk.Name,
                UpdatedAt = now,
                UserId = uid,
                Comment = reqItemBulk.Comment,
                PurchaseStore = reqItemBulk.PurchaseStore,
                PurchaseValue = reqItemBulk.PurchaseValue,
                ResaleValue = reqItemBulk.ResaleValue,
                SubCategoryId = reqItemBulk.Category.SubCategoryId,
                TechnicalDescription = reqItemBulk.TechnicalDescription,
                WithdrawalDate = reqItemBulk.WithdrawalDate,
            }).ToList();

            int created = itemRepo.CreateBulk(items);

            if (created == reqItemBulk.Quantity)
            {
                var historics = items.Select(i => new ItemHistoric
                {
                    ItemId = i.Id,
                    ItemHistoricTypeId = 1,
                    UserId = uid,
                    CreatedAt = DateTime.UtcNow
                }).ToList();

                await itemHistoricService.AddRangeAsync(historics);

                return new BaseResp(new { count = created });
            }
            else
                return new BaseResp(ErrorCode.ErrorCreatingObject, "Não foi possível cadastrar todos os itens.");
        }

        public async Task<BaseResp> DeleteItem(int uid, int id, string filePath)
        {
            Item? item = await itemRepo.GetById(uid, id);

            if (item == null)
                return new BaseResp(ErrorCode.InvalidId, "Invalid id");

            string? fileName1 = item.Image1;
            string? fileName2 = item.Image2;

            int respExec = itemRepo.Inactivate(uid, id);

            if (respExec == 1)
            {
                // Itens associados a este perdem a referência ao pai excluído
                await itemRepo.DetachChildrenAsync(uid, id);

                if (fileName1 != null)
                {
                    System.IO.File.Delete(Path.Combine(filePath, fileName1));
                    ItemThumbnail.Delete(filePath, fileName1);
                }

                if (fileName2 != null)
                    System.IO.File.Delete(Path.Combine(filePath, fileName2));

                await itemHistoricService.AddAsync(new ItemHistoric
                {
                    ItemId = id,
                    ItemHistoricTypeId = 3,
                    UserId = uid,
                    CreatedAt = DateTime.UtcNow
                });

                return new BaseResp(1);
            }
            else
                return new BaseResp(ErrorCode.ErrorDeletingObject, "Não foi possivel excluir.");
        }

        public async Task<BaseResp> DeleteItemImage(int uid, int id, string fileName, string filePath)
        {
            Item? item = await itemRepo.GetById(uid, id);

            if (item == null)
                return new BaseResp(ErrorCode.InvalidId, "Invalid id");

            if (item.Image1 != null && item.Image1 == fileName)
            {
                System.IO.File.Delete(Path.Combine(filePath, fileName));
                ItemThumbnail.Delete(filePath, fileName);
                item.Image1 = null;
            }

            if (item.Image2 != null && item.Image2 == fileName)
            {
                System.IO.File.Delete(Path.Combine(filePath, fileName));
                item.Image2 = null;
            }

            int respExec = itemRepo.Update(item);

            if (respExec > 0)
            {
                Item? createdCompleteItem = await itemRepo.GetById(uid, item.Id);

                if (createdCompleteItem != null)
                {
                    ResItem? resItem = BuildResItem(createdCompleteItem);

                    return new BaseResp(resItem);
                }
                else throw new Exception($"N�o foi possivel recuperar o item de id: {item.Id}");
            }
            else
                return new BaseResp(ErrorCode.ErrorUpdatingObject, "N�o foi possivel atualizar o Item.");
        }

        public async Task<BaseResp> GetAsync(int uid, int page, string imagesPath)
        {
            if (page <= 0)
                return new BaseResp(ErrorCode.InvalidPage, "Invalid page");

            List<Item>? items = await itemRepo.GetAsync(uid, page, pageSize);

            return new BaseResp(BuildListResItems(items, imagesPath));
        }

        public async Task<BaseResp> GetBySearch(int uid, int page, ReqSearchItem reqSearchItem, string imagesPath)
        {
            if (page <= 0)
                return new BaseResp(ErrorCode.InvalidPage, "Invalid page");

            List<Item>? items = await itemRepo.GetBySearchAsync(uid, page, pageSize, reqSearchItem);

            return new BaseResp(BuildListResItems(items, imagesPath));
        }

        public async Task<BaseResp> GetTotalItemsPagesAsync(int uid)
        {
            int totalItems = await itemRepo.GetTotalAsync(uid);

            double fractionalTotalPages = totalItems / (double)pageSize;

            if (!(fractionalTotalPages % 1 == 0)) fractionalTotalPages += 1;

            int totalPage = Convert.ToInt32(Math.Round(fractionalTotalPages, 0, MidpointRounding.ToZero));

            ResTotalItems resTotalItems = new() { TotalItems = totalItems, TotalPages = totalPage };

            return new BaseResp(resTotalItems);
        }

        public async Task<BaseResp> GetTotalItemsPagesBySearchAsync(int uid, ReqSearchItem reqSearchItem)
        {
            int totalItems = await itemRepo.GetTotalBySearchAsync(uid, reqSearchItem);

            double fractionalTotalPages = totalItems / (double)pageSize;

            if (!(fractionalTotalPages % 1 == 0)) fractionalTotalPages += 1;

            int totalPage = Convert.ToInt32(Math.Round(fractionalTotalPages, 0, MidpointRounding.ToZero));

            ResTotalItems resTotalItems = new() { TotalItems = totalItems, TotalPages = totalPage };

            return new BaseResp(resTotalItems);
        }

        public async Task<BaseResp> GetById(int uid, int id)
        {
            Item? item = await itemRepo.GetById(uid, id);

            if (item == null)
                return new BaseResp(ErrorCode.InvalidId, "Invalid id");

            ResItem? resItem = BuildResItem(item);

            return new BaseResp(resItem);
        }

        public async Task<BaseResp> CheckItemNameExistsAsync(int uid, string name, int? excludeId)
        {
            if (string.IsNullOrWhiteSpace(name))
                return new BaseResp(new { exists = false });

            Item? existingItem = await itemRepo.GetByNameAsync(uid, name.Trim());

            bool exists = existingItem is not null && (excludeId is null || existingItem.Id != excludeId);

            return new BaseResp(new { exists });
        }

        /// <summary>Itens da listagem principal, já com a miniatura da foto (evita uma requisição por item).</summary>
        private static List<ResItem> BuildListResItems(List<Item>? items, string imagesPath)
        {
            List<ResItem> resItems = [];

            foreach (Item item in items ?? [])
            {
                ResItem? resItem = BuildResItem(item);

                if (resItem == null) continue;

                byte[]? thumbnail = item.Image1 is null ? null : ItemThumbnail.GetOrCreate(imagesPath, item.Image1);

                resItems.Add(thumbnail is null ? resItem : resItem with { ThumbnailBase64 = Convert.ToBase64String(thumbnail) });
            }

            return resItems;
        }

        protected static ResItem? BuildResItem(Item? item)
        {
            ResItem? resItem = null;

            if (item != null)
            {
                resItem = new()
                {
                    Id = item.Id,
                    Category = new ResItemCategory()
                    {
                        Id = item.Category?.Id,
                        Name = item.Category?.Name,
                        Color = item.Category?.Color,
                        SubCategory = (item.SubCategory is not null) ? new ResItemSubCategory()
                        {
                            Id = item.SubCategory?.Id,
                            Name = item.SubCategory?.Name,
                            IconName = item.SubCategory?.IconName,
                        } : null,
                    },
                    Name = item.Name,
                    AcquisitionDate = item.AcquisitionDate,
                    AcquisitionType = (item.AcquisitionType is not null) ? new ResItemAcquisitionType()
                    {
                        Id = item.AcquisitionType?.Id,
                        Name = item.AcquisitionType?.Name,
                    } : null,
                    Comment = item.Comment,
                    Image1 = item.Image1,
                    Image2 = item.Image2,
                    CreatedAt = item.CreatedAt,
                    PurchaseStore = item.PurchaseStore,
                    PurchaseValue = item.PurchaseValue,
                    ResaleValue = item.ResaleValue,
                    Situation = new ResItemItemSituation() { Id = item.ItemSituation?.Id, Name = item.ItemSituation?.Name },
                    TechnicalDescription = item.TechnicalDescription,
                    UpdatedAt = item.UpdatedAt,
                    WithdrawalDate = item.WithdrawalDate,
                    ParentItem = (item.ParentItem is not null) ? new ResItemParent
                    {
                        Id = item.ParentItem.Id,
                        Name = item.ParentItem.Name,
                    } : null,
                };
            }

            return resItem;
        }

        public async Task<BaseResp> UpdateItem(ReqItem reqItem, int uid, int id)
        {
            string? validateError = reqItem.Validate();
            if (!string.IsNullOrEmpty(validateError)) return new BaseResp(ErrorCode.InvalidObject, validateError);

            Item? oldItem = await itemRepo.GetById(uid, id);

            if (oldItem == null) return new BaseResp(ErrorCode.InvalidId, "Invalid id");

            string? parentValidateError = await ValidateParentItemAsync(uid, reqItem.ParentItemId, id);
            if (!string.IsNullOrEmpty(parentValidateError)) return new BaseResp(ErrorCode.InvalidObject, parentValidateError);

            string? categoryValidateError = await ValidateCategoryAsync(uid, reqItem.Category, oldItem);
            if (!string.IsNullOrEmpty(categoryValidateError)) return new BaseResp(ErrorCode.InvalidObject, categoryValidateError);

            Item item = new()
            {
                Id = id,
                AcquisitionDate = reqItem.AcquisitionDate,
                AcquisitionTypeId = reqItem.AcquisitionType,
                CategoryId = reqItem.Category.CategoryId,
                CreatedAt = oldItem.CreatedAt,
                ItemSituationId = reqItem.SituationId,
                Name = reqItem.Name,
                UpdatedAt = DateTime.UtcNow,
                UserId = oldItem.UserId,
                Comment = reqItem.Comment,
                PurchaseStore = reqItem.PurchaseStore,
                PurchaseValue = reqItem.PurchaseValue,
                ResaleValue = reqItem.ResaleValue,
                SubCategoryId = reqItem.Category.SubCategoryId,
                TechnicalDescription = reqItem.TechnicalDescription,
                WithdrawalDate = reqItem.WithdrawalDate,
                ParentItemId = reqItem.ParentItemId,
                Image1 = oldItem.Image1,
                Image2 = oldItem.Image2,
            };

            int respExec = itemRepo.Update(item);

            if (respExec == 1)
            {
                Item? createdCompleteItem = await itemRepo.GetById(uid, item.Id);

                if (createdCompleteItem != null)
                {
                    await itemHistoricService.BuildAndCreateItemUpdateHistoricAsync(oldItem, createdCompleteItem);

                    ResItem? resItem = BuildResItem(createdCompleteItem);

                    return new BaseResp(resItem);
                }
                else throw new Exception($"Não foi possivel recuperar o item de id: {item.Id}");
            }
            else
                return new BaseResp(ErrorCode.ErrorCreatingObject, "Não foi possivel adicionar.");
        }

        public BaseResp UpdateItemFileNames(int uid, int id, string? fileName1, string? fileName2)
        {
            int respExec = itemRepo.UpdateFileNames(uid, id, fileName1, fileName2);

            if (respExec == 1)
                return new BaseResp(new ResItemImages { Image1 = fileName1, Image2 = fileName2 });
            else
                return new BaseResp(ErrorCode.ErrorUpdatingObject, "N�o foi possivel atualizar.");
        }

        public async Task<bool> CheckItemImageNameAsync(int uid, int id, string imageName) => await itemRepo.CheckItemImageNameAsync(uid, id, imageName);

        public async Task<BaseResp> GetChildrenAsync(int uid, int id)
        {
            List<Item>? children = await itemRepo.GetChildrenAsync(uid, id);
            List<ResItem> resItems = [];

            if (children != null && children.Count > 0)
                foreach (Item child in children)
                {
                    ResItem? builtResItem = BuildResItem(child);

                    if (builtResItem != null)
                        resItems.Add(builtResItem);
                }

            return new BaseResp(resItems);
        }

        /// <summary>
        /// Associa (ou remove a associação de) um item a um item pai, sem exigir o payload completo do item —
        /// usado pela tela do item pai, ao associar/desassociar um item filho já existente.
        /// </summary>
        public async Task<BaseResp> SetParentItemAsync(int uid, int id, int? parentItemId)
        {
            Item? oldItem = await itemRepo.GetById(uid, id);

            if (oldItem == null) return new BaseResp(ErrorCode.InvalidId, "Invalid id");

            string? parentValidateError = await ValidateParentItemAsync(uid, parentItemId, id);
            if (!string.IsNullOrEmpty(parentValidateError)) return new BaseResp(ErrorCode.InvalidObject, parentValidateError);

            Item item = new()
            {
                Id = id,
                AcquisitionDate = oldItem.AcquisitionDate,
                AcquisitionTypeId = oldItem.AcquisitionTypeId,
                CategoryId = oldItem.CategoryId,
                CreatedAt = oldItem.CreatedAt,
                ItemSituationId = oldItem.ItemSituationId,
                Name = oldItem.Name,
                UpdatedAt = DateTime.UtcNow,
                UserId = oldItem.UserId,
                Comment = oldItem.Comment,
                PurchaseStore = oldItem.PurchaseStore,
                PurchaseValue = oldItem.PurchaseValue,
                ResaleValue = oldItem.ResaleValue,
                SubCategoryId = oldItem.SubCategoryId,
                TechnicalDescription = oldItem.TechnicalDescription,
                WithdrawalDate = oldItem.WithdrawalDate,
                Image1 = oldItem.Image1,
                Image2 = oldItem.Image2,
                ParentItemId = parentItemId,
            };

            int respExec = itemRepo.Update(item);

            if (respExec != 1)
                return new BaseResp(ErrorCode.ErrorUpdatingObject, "Não foi possivel atualizar o Item.");

            Item? updatedItem = await itemRepo.GetById(uid, id);

            if (updatedItem == null)
                throw new Exception($"Não foi possivel recuperar o item de id: {id}");

            await itemHistoricService.BuildAndCreateItemUpdateHistoricAsync(oldItem, updatedItem);

            ResItem? resItem = BuildResItem(updatedItem);

            return new BaseResp(resItem);
        }

        /// <summary>
        /// Valida a associação de um item pai: precisa existir, pertencer ao usuário, estar ativo,
        /// não ser o próprio item, não ter pai (limite de 2 níveis) e o item atual não pode já ter filhos.
        /// </summary>
        private async Task<string?> ValidateParentItemAsync(int uid, int? parentItemId, int? currentItemId)
        {
            if (parentItemId is null) return null;

            if (currentItemId is not null && parentItemId == currentItemId)
                return "Um item não pode ser associado a si mesmo.";

            Item? parent = await itemRepo.GetById(uid, parentItemId.Value);

            if (parent is null)
                return "Item pai inválido ou inexistente.";

            if (parent.ParentItemId is not null)
                return "Não é possível associar a um item que já está associado a outro item.";

            if (currentItemId is not null)
            {
                List<Item>? children = await itemRepo.GetChildrenAsync(uid, currentItemId.Value);

                if (children is { Count: > 0 })
                    return "Este item já possui itens associados a ele e não pode ser associado a outro item.";
            }

            return null;
        }

        /// <summary>
        /// A categoria e a subcategoria precisam ser do usuário ou do sistema: apagar uma categoria apaga os itens
        /// dela, então um item nunca pode depender da categoria de outra pessoa. O que o item já usava continua
        /// aceito, para não impedir a edição quando a categoria foi inativada.
        /// </summary>
        private async Task<string?> ValidateCategoryAsync(int uid, ReqItemCategory reqCategory, Item? oldItem)
        {
            if (reqCategory.CategoryId != oldItem?.CategoryId
                && await categoryDAL.GetByIdAsync(uid, reqCategory.CategoryId) is null)
                return "Categoria não encontrada.";

            if (reqCategory.SubCategoryId is int subCategoryId && subCategoryId != oldItem?.SubCategoryId
                && await subCategoryDAL.GetById(uid, subCategoryId) is null)
                return "Subcategoria não encontrada.";

            return null;
        }

        /// <summary>
        /// to recover the lists needed on the upsert item screen
        /// </summary>
        /// <param name="uid"></param>
        /// <returns></returns>
        /// acquisition types, categories with subcategories, item situations, last 5 purchaseStores
        public async Task<BaseResp> GetConfigs(int uid)
        {
            var itemSituationsDTO = await itemSituationRepo.Get(uid);

            List<ResItemSituation> resItemsSituations = ItemSituationService.BuildItemSituation(itemSituationsDTO);


            var acquisitionTypesDTO = await acquisitionTypeRepo.Get(uid);

            var resAcquisitionTypes = AcquisitionTypeService.BuildResAcquisitionType(acquisitionTypesDTO);

            var categoryWithSubCategoriesDTO = await categoryDAL.GetByIdWithSubCategoriesAsync(uid, null);

            var resCategoryWithSubCategories = CategoryService.BuildResCategoryWithSubCategories(categoryWithSubCategoriesDTO);

            var lastPurchaseStores = await itemRepo.GetLastPurchaseStores(uid, 5);

            ResItemConfigs itemConfigs = new()
            {
                ItemSituations = resItemsSituations,
                Categories = resCategoryWithSubCategories,
                AcquisitionTypes = resAcquisitionTypes,
                LastPurchaseStores = lastPurchaseStores,
            };

            return new BaseResp(itemConfigs);
        }

        public async Task<BaseResp> GetItemsSituationsGroupingWithQuantities(int uid)
        {
            List<ResItemSituationsGroupingWithQuantities> itemSituationsGroupingWithQuantities = await itemRepo.GetItemSituationsWithQuantities(uid);

            return new BaseResp(itemSituationsGroupingWithQuantities);
        }

    }
}
