using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IGolemWorldService
    {
        /// <summary>O que os golens dos outros jogadores estão fazendo. Só leitura. Exige a skill Incursions, como a aba.</summary>
        Task<GolemsWorldRes> GetAsync(int uid);
    }

    public class GolemWorldService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules) : IGolemWorldService
    {
        public async Task<GolemsWorldRes> GetAsync(int uid)
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            GolemWorldOptions config = rules.Balance.Incursions.World;
            DateTime now = rules.UtcNow;
            DateTime since = now.AddHours(-config.ReturnedHours);

            PlayerDTO me = await ShardsQueries.GetPlayerAsync(ctx, uid);
            if (!IncursionTracker.IsUnlocked(await ShardsQueries.GetSkillLevelAsync(ctx, me.Id, SkillType.Incursions)))
                throw new ShardsException(ShardsErrorCode.SkillLocked);

            // chamar de volta antecipa EndsAtUtc, então o fim no futuro basta para dizer que está em rota
            IQueryable<IncursionDTO> running = ctx.Incursion.AsNoTracking().Where(i => i.EndsAtUtc > now);
            IQueryable<IncursionDTO> finished = ctx.Incursion.AsNoTracking().Where(i => i.EndsAtUtc <= now && i.EndsAtUtc > since && i.ChambersCleared > 0);

            List<IncursionDTO> active = await running
                .Where(i => i.PlayerId != me.Id)
                .OrderByDescending(i => i.SentAtUtc).ThenBy(i => i.Id)
                .Take(config.MaxItems)
                .Include(i => i.Chambers)
                .ToListAsync();

            // cada golem aparece uma vez: fora quem está em rota, e de quem voltou mais de uma vez só a última
            List<IncursionDTO> returned = await finished
                .Where(i => i.PlayerId != me.Id
                    && !running.Any(r => r.PlayerId == i.PlayerId)
                    && !finished.Any(f => f.PlayerId == i.PlayerId && f.EndsAtUtc > i.EndsAtUtc))
                .OrderByDescending(i => i.EndsAtUtc).ThenBy(i => i.Id)
                .Take(config.MaxItems)
                .Include(i => i.Chambers)
                .ToListAsync();

            int[] ids = active.Concat(returned).Select(i => i.PlayerId).Distinct().ToArray();
            Dictionary<int, PlayerDTO> players = await ctx.Player.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

            // um jogador que apagou a conta entre as consultas simplesmente sai da lista
            List<WorldGolemRes> ToRes(List<IncursionDTO> list, bool back) => list
                .Where(i => players.ContainsKey(i.PlayerId))
                .Select(i => new WorldGolemRes { Player = ToPlayerRes(players[i.PlayerId]), Activity = GolemActivity.Incursion, Incursion = ToIncursionRes(i, now, back) })
                .ToList();

            return new GolemsWorldRes { ServerTimeUtc = now, Active = ToRes(active, false), Returned = ToRes(returned, true) };
        }

        private static WorldPlayerRes ToPlayerRes(PlayerDTO player) =>
            new() { PublicId = player.PublicId, Name = player.PublicName, Level = player.Level, IsBot = player.IsBot };

        private WorldIncursionRes ToIncursionRes(IncursionDTO incursion, DateTime now, bool back) => new()
        {
            Route = incursion.Route,
            Name = rules.FindRoute(incursion.Route)?.Name ?? "",
            ChamberCount = incursion.Chambers.Count,
            // todo envio vence ao menos a câmara 1, e as câmaras de uma rota duram o mesmo
            ChamberMinutes = (int)Math.Round((incursion.Chambers.Single(c => c.Number == 1).EndsAtUtc!.Value - incursion.SentAtUtc!.Value).TotalMinutes),
            SentAtUtc = incursion.SentAtUtc!.Value,
            ReturnedAtUtc = back ? incursion.EndsAtUtc : null,
            RouteCleared = back ? incursion.EndReason == IncursionEndReason.Cleared : null,
            // o mesmo "agora" da consulta: com outro, uma rota ainda em Active poderia já mostrar a última câmara
            ChambersCleared = incursion.Chambers
                .Where(c => c.Number <= incursion.ChambersCleared && c.EndsAtUtc <= now)
                .OrderBy(c => c.Number)
                .Select(c => new WorldChamberRes { Number = c.Number, OreType = c.Ore, Quantity = c.Reward })
                .ToList(),
        };
    }
}
