using Inventory.Model.DTOs;
using Inventory.Repo;
using Inventory.Repo.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Repo
{
    public class ItemIdentificationRepo(IDbContextFactory<InventoryDbCtx> dbCtx) : IItemIdentificationRepo
    {
        public async Task CreateAsync(ItemIdentification identification)
        {
            using var context = dbCtx.CreateDbContext();
            context.ItemIdentification.Add(identification);
            await context.SaveChangesAsync();
        }

        public async Task<ItemIdentification?> GetByIdAsync(int uid, int id)
        {
            using var context = dbCtx.CreateDbContext();
            return await context.ItemIdentification.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
        }

        public async Task UpdateAsync(ItemIdentification identification)
        {
            using var context = dbCtx.CreateDbContext();
            context.ItemIdentification.Update(identification);
            await context.SaveChangesAsync();
        }

        public async Task<int> CountSinceAsync(int uid, DateTime since)
        {
            using var context = dbCtx.CreateDbContext();
            return await context.ItemIdentification.CountAsync(x => x.UserId == uid && x.CreatedAt >= since);
        }

        public async Task<List<string>> GetPhotoNamesAsync(int uid)
        {
            using var context = dbCtx.CreateDbContext();
            return await context.ItemIdentification.Where(x => x.UserId == uid).Select(x => x.PhotoName).ToListAsync();
        }

        public async Task DeleteAllAsync(int uid)
        {
            using var context = dbCtx.CreateDbContext();
            await context.ItemIdentification.Where(x => x.UserId == uid).ExecuteDeleteAsync();
        }
    }
}
