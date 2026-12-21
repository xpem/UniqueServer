using Microsoft.EntityFrameworkCore;

namespace FinancialService.Repo
{
    public interface IFinancialDataRepo
    {
        /// <summary>Permanently deletes everything the user has in the financial data, historic included.</summary>
        Task DeleteAllAsync(int uid);
    }

    public class FinancialDataRepo(IDbContextFactory<FinancialDbctx> dbCtx) : IFinancialDataRepo
    {
        public async Task DeleteAllAsync(int uid)
        {
            using FinancialDbctx context = await dbCtx.CreateDbContextAsync();

            // The connection retries on failure, so the transaction has to be repeated as a whole.
            await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await context.Database.BeginTransactionAsync();

                // ExecuteDelete does not go through SaveChanges: it records no historic and is the only
                // way to remove the historic, which is append-only everywhere else.
                // Transactions go first because they reference accounts and categories.
                await context.Transaction.Where(t => t.UserId == uid).ExecuteDeleteAsync();
                await context.RecurringRule.Where(r => r.UserId == uid).ExecuteDeleteAsync();
                await context.Account.Where(a => a.UserId == uid).ExecuteDeleteAsync();

                // System default categories belong to everyone. Category ownership is not validated on sync, so
                // one still used by someone else cannot be deleted: it stays, without owner or original name.
                var categories = context.TransactionCategory.Where(c => c.UserId == uid && !c.SystemDefault);
                await categories.Where(c => !context.Transaction.Any(t => t.CategoryId == c.Id)
                                         && !context.RecurringRule.Any(r => r.CategoryId == c.Id)).ExecuteDeleteAsync();
                await categories.ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.Name, "Removida")
                    .SetProperty(c => c.UserId, (int?)null));

                await context.FinancialHistoric.Where(h => h.UserId == uid).ExecuteDeleteAsync();

                await tx.CommitAsync();
            });
        }
    }
}
