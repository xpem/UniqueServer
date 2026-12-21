using Microsoft.EntityFrameworkCore;

namespace Shards.Repo
{
    public interface IShardsDataRepo
    {
        /// <summary>Apaga o jogador do usuário e todo o progresso dele.</summary>
        Task DeleteAllAsync(int uid);
    }

    public class ShardsDataRepo(IDbContextFactory<ShardsDbctx> dbCtx) : IShardsDataRepo
    {
        public async Task DeleteAllAsync(int uid)
        {
            await using var context = await dbCtx.CreateDbContextAsync();

            // todas as outras tabelas apontam para o jogador com exclusão em cascata
            await context.Player.Where(x => x.UserId == uid).ExecuteDeleteAsync();
        }
    }
}
