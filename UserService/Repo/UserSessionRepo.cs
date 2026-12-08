using Microsoft.EntityFrameworkCore;
using UserManagementService.Model;

namespace UserManagementService.Repo
{
    public class UserSessionRepo(IDbContextFactory<UserManagementDbCtx> dbCtx) : IUserSessionRepo
    {
        public async Task CreateAsync(UserSession userSession)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();
            await dbContext.UserSession.AddAsync(userSession);
            await dbContext.SaveChangesAsync();
        }

        public async Task<UserSession?> GetByAnyHashAsync(string refreshTokenHash)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            // o hash atual tem prioridade sobre o anterior
            return await dbContext.UserSession.AsNoTracking()
                       .FirstOrDefaultAsync(x => x.RefreshTokenHash == refreshTokenHash)
                   ?? await dbContext.UserSession.AsNoTracking()
                       .FirstOrDefaultAsync(x => x.PreviousRefreshTokenHash == refreshTokenHash);
        }

        public async Task<bool> TryRotateAsync(int sessionId, string expectedCurrentHash, string newHash, DateTime newExpiresAt,
            string? previousHash, DateTime? previousValidUntil, DateTime lastUsedAt)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            int rows = await dbContext.UserSession
                .Where(x => x.Id == sessionId && x.RefreshTokenHash == expectedCurrentHash && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.RefreshTokenHash, newHash)
                    .SetProperty(x => x.ExpiresAt, newExpiresAt)
                    .SetProperty(x => x.PreviousRefreshTokenHash, previousHash)
                    .SetProperty(x => x.PreviousValidUntil, previousValidUntil)
                    .SetProperty(x => x.LastUsedAt, lastUsedAt));

            return rows == 1;
        }

        public async Task<int> RevokeAllAsync(int userId, DateTime revokedAt)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            return await dbContext.UserSession
                .Where(x => x.UserId == userId && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, revokedAt));
        }

        public async Task<int> DeleteStaleAsync(int userId, DateTime now)
        {
            await using var dbContext = await dbCtx.CreateDbContextAsync();

            return await dbContext.UserSession
                .Where(x => x.UserId == userId && (x.ExpiresAt < now || x.RevokedAt != null))
                .ExecuteDeleteAsync();
        }
    }
}
