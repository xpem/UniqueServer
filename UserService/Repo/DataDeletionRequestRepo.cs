using Microsoft.EntityFrameworkCore;
using UserManagementService.Model;

namespace UserManagementService.Repo
{
    public class DataDeletionRequestRepo(IDbContextFactory<UserManagementDbCtx> dbCtx) : IDataDeletionRequestRepo
    {
        public async Task CreateAsync(DataDeletionRequest request)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();
            await dbContext.DataDeletionRequest.AddAsync(request);
            await dbContext.SaveChangesAsync();
        }

        public async Task<DataDeletionRequest?> GetByConfirmTokenHashAsync(string hash)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();
            return await dbContext.DataDeletionRequest.AsNoTracking().FirstOrDefaultAsync(x => x.ConfirmTokenHash == hash);
        }

        public async Task CancelPendingAsync(int userId, DateTime cancelledAt)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();
            await dbContext.DataDeletionRequest
                .Where(x => x.UserId == userId && x.CancelledAt == null && x.ExecutedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CancelledAt, cancelledAt));
        }

        public async Task<bool> TryCancelAsync(int id, DateTime cancelledAt)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            int rows = await dbContext.DataDeletionRequest
                .Where(x => x.Id == id && x.CancelledAt == null && x.ExecutedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CancelledAt, cancelledAt));

            return rows == 1;
        }

        public async Task<bool> TryMarkExecutedAsync(int id, DateTime executedAt)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            int rows = await dbContext.DataDeletionRequest
                .Where(x => x.Id == id && x.CancelledAt == null && x.ExecutedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExecutedAt, executedAt));

            return rows == 1;
        }
    }
}
