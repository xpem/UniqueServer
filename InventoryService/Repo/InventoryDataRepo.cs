using InventoryRepos.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace InventoryRepos
{
    public class InventoryDataRepo(IDbContextFactory<InventoryDbCtx> dbCtx) : IInventoryDataRepo
    {
        private const string RemovedName = "Removida";

        public async Task<List<string>> GetImageNamesAsync(int uid)
        {
            using var context = dbCtx.CreateDbContext();

            var images = await context.Item.Where(x => x.UserId == uid && (x.Image1 != null || x.Image2 != null))
                .Select(x => new { x.Image1, x.Image2 }).ToListAsync();

            return [.. images.SelectMany(x => new[] { x.Image1, x.Image2 }).OfType<string>()];
        }

        public async Task DeleteAllAsync(int uid)
        {
            using var context = dbCtx.CreateDbContext();

            // a conexão tenta de novo em caso de falha, então a transação precisa ser repetida inteira
            await context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var tx = await context.Database.BeginTransactionAsync();

                // os campos alterados de cada histórico saem em cascata
                await context.ItemHistoric.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await context.SubCategoryHistoric.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await context.CategoryHistoric.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await context.Item.Where(x => x.UserId == uid).ExecuteDeleteAsync();

                // O cadastro de item não confere o dono da categoria, e apagar a categoria apagaria em cascata
                // os itens de outra pessoa. O que ainda estiver em uso fica, sem dono e sem o nome original.
                var subCategories = context.SubCategory.Where(x => x.UserId == uid && !x.SystemDefault);
                await subCategories.Where(x => !context.Item.Any(i => i.SubCategoryId == x.Id)).ExecuteDeleteAsync();
                await subCategories.ExecuteUpdateAsync(y => y
                    .SetProperty(z => z.Name, RemovedName)
                    .SetProperty(z => z.UserId, (int?)null));

                var categories = context.Category.Where(x => x.UserId == uid && !x.SystemDefault);
                await categories.Where(x => !context.Item.Any(i => i.CategoryId == x.Id)
                                         && !context.SubCategory.Any(s => s.CategoryId == x.Id)).ExecuteDeleteAsync();
                await categories.ExecuteUpdateAsync(y => y
                    .SetProperty(z => z.Name, RemovedName)
                    .SetProperty(z => z.UserId, (int?)null));

                await tx.CommitAsync();
            });
        }
    }
}
