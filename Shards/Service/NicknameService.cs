using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface INicknameService
    {
        /// <summary>Troca o apelido que os outros jogadores veem. Nulo ou vazio volta ao nome automático.</summary>
        Task<SetNicknameRes> SetAsync(int uid, string? nickname);
    }

    public class NicknameService(IDbContextFactory<ShardsDbctx> dbFactory, ShardsMapper mapper, IOptionsMonitor<NicknameOptions> options) : INicknameService
    {
        public Task<SetNicknameRes> SetAsync(int uid, string? nickname)
        {
            string? name = NicknameRules.Parse(nickname, options.CurrentValue.BlockedTerms);
            string? key = name is null ? null : NicknameRules.KeyOf(name);

            // dois pedidos simultâneos do mesmo apelido: o segundo viola o índice único, a ação se repete e aqui o encontra em uso
            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);

                if (key is not null && await ctx.Player.AnyAsync(p => p.NicknameKey == key && p.Id != player.Id))
                    throw new ShardsException(ShardsErrorCode.NicknameTaken);

                player.Nickname = name;
                player.NicknameKey = key;
                await ctx.SaveChangesAsync();

                return new SetNicknameRes { Player = mapper.ToPlayerRes(player) };
            });
        }
    }
}
