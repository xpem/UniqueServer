using FinancialService.Model.DTO;
using Microsoft.EntityFrameworkCore;

namespace FinancialService.Repo
{
    public interface IFinancialHistoricRepo
    {
        Task<List<FinancialHistoricDTO>> GetAsync(int uid, FinancialHistoricEntity? entityType, Guid? entityGuid, long? beforeId, int count);
        Task<Dictionary<int, string>> GetAccountNamesAsync(int uid);
        Task<Dictionary<int, string>> GetCategoryNamesAsync(int uid);
    }

    /// <summary>Read-only: the historic is written by FinancialDbctx.</summary>
    public class FinancialHistoricRepo(IDbContextFactory<FinancialDbctx> dbCtx) : IFinancialHistoricRepo
    {
        public async Task<List<FinancialHistoricDTO>> GetAsync(int uid, FinancialHistoricEntity? entityType, Guid? entityGuid, long? beforeId, int count)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            IQueryable<FinancialHistoricDTO> query = context.FinancialHistoric.AsNoTracking().Where(h => h.UserId == uid);

            if (entityType is not null) query = query.Where(h => h.EntityType == entityType);
            if (entityGuid is not null) query = query.Where(h => h.EntityGuid == entityGuid);
            if (beforeId is not null) query = query.Where(h => h.Id < beforeId);

            return await query.OrderByDescending(h => h.Id).Take(count).ToListAsync();
        }

        public async Task<Dictionary<int, string>> GetAccountNamesAsync(int uid)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            return await context.Account.Where(a => a.UserId == uid).ToDictionaryAsync(a => a.Id, a => a.Name);
        }

        public async Task<Dictionary<int, string>> GetCategoryNamesAsync(int uid)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();
            return await context.TransactionCategory
                .Where(c => c.UserId == uid || (c.UserId == null && c.SystemDefault))
                .ToDictionaryAsync(c => c.Id, c => c.Name);
        }
    }
}
