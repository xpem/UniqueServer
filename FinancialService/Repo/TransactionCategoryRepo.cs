using FinancialService.Model.DTO;
using Microsoft.EntityFrameworkCore;

namespace FinancialService.Repo
{
    public interface ITransactionCategoryRepo
    {
        Task<List<TransactionCategoryDTO>> GetByUid(int uid, DateTime updatedAt, int page, int pageSize);
        Task<TransactionCategoryDTO?> FindByCategoryIdAsync(Guid categoryId, int userId);
        /// <summary>True when the category belongs to the user or is a system default, even if inactive.</summary>
        Task<bool> IsAvailableToUserAsync(int id, int uid);
        Task<TransactionCategoryDTO> AddAsync(TransactionCategoryDTO dto);
        Task UpdateAsync(TransactionCategoryDTO dto);
    }

    public class TransactionCategoryRepo(IDbContextFactory<FinancialDbctx> dbCtx) : ITransactionCategoryRepo
    {
        public async Task<List<TransactionCategoryDTO>> GetByUid(int uid, DateTime updatedAt, int page, int pageSize)
        {
            DateTime updatedAtUtc = DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc);
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            List<TransactionCategoryDTO> categories = await context.TransactionCategory
                .Where(c => (c.UserId == uid || c.SystemDefault) && c.UpdatedAt > updatedAtUtc)
                .OrderBy(c => c.UpdatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return categories;
        }

        public async Task<TransactionCategoryDTO?> FindByCategoryIdAsync(Guid categoryId, int userId)
        {
            if (categoryId == Guid.Empty) return null;

            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            return await context.TransactionCategory
                .FirstOrDefaultAsync(c => c.CategoryId == categoryId && c.UserId == userId);
        }

        public async Task<bool> IsAvailableToUserAsync(int id, int uid)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            return await context.TransactionCategory.AnyAsync(c => c.Id == id && (c.UserId == uid || c.SystemDefault));
        }

        public async Task<TransactionCategoryDTO> AddAsync(TransactionCategoryDTO dto)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            context.TransactionCategory.Add(dto);
            await context.SaveChangesAsync();
            return dto;
        }

        public async Task UpdateAsync(TransactionCategoryDTO dto)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            context.TransactionCategory.Update(dto);
            await context.SaveChangesAsync();
        }
    }
}
