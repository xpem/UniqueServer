using FinancialService.Model.DTO;
using FinancialService.Model.Req;
using FinancialService.Model.Res;
using FinancialService.Repo;

namespace FinancialService.Service
{
    public interface ITransactionCategoryService
    {
        Task<List<TransactionCategoryRes>> GetByUid(int uid, DateTime updatedAt, int page);
        Task<TransactionCategoryUpsertRes> UpsertAsync(TransactionCategoryReq req, int uid);
    }

    public class TransactionCategoryService(ITransactionCategoryRepo transactionCategoryRepo) : ITransactionCategoryService
    {
        public async Task<List<TransactionCategoryRes>> GetByUid(int uid, DateTime updatedAt, int page)
        {
            List<TransactionCategoryDTO> categories = await transactionCategoryRepo.GetByUid(uid, updatedAt, page, 100);
            return [.. categories.Select(c => new TransactionCategoryRes
            {
                Id = c.Id,
                CategoryId = c.CategoryId,
                UpdatedAt = c.UpdatedAt,
                SystemDefault = c.SystemDefault,
                Name = c.Name,
                Inactive = c.Inactive,
                Color = c.Color,
                IsMainTransactionCategory = c.IsMainTransactionCategory,
                ParentTransactionCategoryId = c.ParentTransactionCategoryId,
                Type = c.Type
            })];
        }

        public async Task<TransactionCategoryUpsertRes> UpsertAsync(TransactionCategoryReq req, int uid)
        {
            // Validate Type if provided
            if (req.Type.HasValue && (req.Type.Value < 0 || req.Type.Value > 2))
                throw new ArgumentException("Invalid category type value.");

            if (req.CategoryId is not null && req.CategoryId != Guid.Empty)
            {
                var existing = await transactionCategoryRepo.FindByCategoryIdAsync(req.CategoryId.Value, uid);
                await ValidateParentAsync(req.ParentTransactionCategoryId, existing?.ParentTransactionCategoryId, uid);

                if (existing is not null)
                {
                    // Update mutable fields
                    existing.Name = req.Name;
                    existing.IsMainTransactionCategory = req.IsMainTransactionCategory;
                    existing.ParentTransactionCategoryId = req.ParentTransactionCategoryId;
                    existing.Inactive = req.Inactive;
                    existing.Color = req.Color;
                    existing.UpdatedAt = DateTime.UtcNow;

                    // If Type is provided, assign it; otherwise preserve existing value
                    if (req.Type.HasValue)
                        existing.Type = (TransactionCategoryType?)req.Type.Value;

                    await transactionCategoryRepo.UpdateAsync(existing);
                    return new TransactionCategoryUpsertRes { Id = existing.Id };
                }
                else
                {
                    // Insert with provided CategoryId
                    var dto = new TransactionCategoryDTO
                    {
                        CategoryId = req.CategoryId,
                        Name = req.Name,
                        IsMainTransactionCategory = req.IsMainTransactionCategory,
                        ParentTransactionCategoryId = req.ParentTransactionCategoryId,
                        Inactive = req.Inactive,
                        Color = req.Color,
                        UserId = uid,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow,
                        Type = req.Type.HasValue ? (TransactionCategoryType?)req.Type.Value : null // Default to null if not provided
                    };
                    var inserted = await transactionCategoryRepo.AddAsync(dto);
                    return new TransactionCategoryUpsertRes { Id = inserted.Id };
                }
            }
            else
            {
                await ValidateParentAsync(req.ParentTransactionCategoryId, storedParentId: null, uid);

                // No CategoryId provided — generate one and insert
                var dto = new TransactionCategoryDTO
                {
                    CategoryId = Guid.NewGuid(),
                    Name = req.Name,
                    IsMainTransactionCategory = req.IsMainTransactionCategory,
                    ParentTransactionCategoryId = req.ParentTransactionCategoryId,
                    Inactive = req.Inactive,
                    Color = req.Color,
                    UserId = uid,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    Type = req.Type.HasValue ? (TransactionCategoryType?)req.Type.Value : null // Default to null if not provided
                };
                var inserted = await transactionCategoryRepo.AddAsync(dto);
                return new TransactionCategoryUpsertRes { Id = inserted.Id };
            }
        }

        /// <summary>
        /// The parent must belong to the user or to the system. The one already stored is always accepted,
        /// otherwise an old category could no longer be edited or inactivated.
        /// </summary>
        private async Task ValidateParentAsync(int? parentId, int? storedParentId, int uid)
        {
            if (parentId is int id && id != storedParentId && !await transactionCategoryRepo.IsAvailableToUserAsync(id, uid))
                throw new ArgumentException($"Parent category {id} not found.");
        }
    }
}
