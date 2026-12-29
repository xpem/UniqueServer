using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IVeinService
    {
        /// <summary>A mina que o jogador ocupa, as que ele pode ocupar (com filtro opcional de minério) e a mina abandonada. Só leitura.</summary>
        /// <param name="sort">"fee" põe a menor taxa primeiro; qualquer outro valor é a ordem padrão, do veio mais cheio.</param>
        Task<VeinsRes> GetAsync(int uid, string? oreType, string? sort = null);

        /// <summary>Ocupa a mina de outro jogador, saindo da atual. VeinFeeChanged se a taxa não é a que ele viu. Ocupar a mina em que já está não muda nada.</summary>
        Task<OccupyVeinRes> OccupyAsync(int uid, OccupyVeinReq? req);

        /// <summary>Gasta energia no veio da mina ocupada. Minera no máximo o que resta e cobra só isso.</summary>
        Task<MineVeinRes> MineAsync(int uid, int times);

        /// <summary>Gasta energia na mina abandonada, que só abre quando o jogador não tem outra mina para minerar.</summary>
        Task<MineVeinRes> MineAbandonedAsync(int uid, int times);

        /// <summary>Sai da mina ocupada. Devolve false se o jogador não estava em nenhuma.</summary>
        Task<bool> LeaveAsync(int uid);
    }

    public class VeinService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IVeinService
    {
        public async Task<VeinsRes> GetAsync(int uid, string? oreType, string? sort = null)
        {
            OreType? filter = string.IsNullOrWhiteSpace(oreType) ? null : ShardsErrors.ParseProduction(oreType);

            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            ctx.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            VeinRes? current = mapper.ToVeinRes(await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id));

            // o empate muda por jogador e dia, para nem todos verem (e disputarem) as mesmas minas: multiplicar por um número
            // sorteado, módulo um primo maior que ele, embaralha os ids sem repetir nenhum
            const long prime = int.MaxValue;
            long shuffle = new Random(unchecked(player.Id * 7919 + rules.DailyDay.DayNumber * 104729)).NextInt64(1, prime);

            // a ordem é daqui, e não do cliente, porque a lista corta em MaxItems
            IQueryable<OpenVein> open = OpenVeins(ctx, player.Id, filter);
            IOrderedQueryable<OpenVein> ordered = string.Equals(sort, "fee", StringComparison.OrdinalIgnoreCase)
                ? open.OrderBy(v => v.Vein.FeePercent).ThenByDescending(v => v.Remaining)
                : open.OrderByDescending(v => v.Remaining).ThenBy(v => v.Vein.FeePercent);

            List<OpenVein> available = await ordered.ThenBy(v => v.Vein.MineId * shuffle % prime)
                .Take(rules.Balance.Veins.MaxItems)
                .ToListAsync();

            bool abandonedOpen = current is null && available.Count == 0 && (filter is null || !await OpenVeins(ctx, player.Id).AnyAsync());

            return new VeinsRes
            {
                ServerTimeUtc = rules.UtcNow,
                Current = current,
                Available = available.Select(mapper.ToAvailableVeinRes).ToList(),
                AbandonedMine = abandonedOpen ? new AbandonedMineRes { OreType = rules.Balance.Veins.AbandonedProduction } : null,
            };
        }

        public Task<OccupyVeinRes> OccupyAsync(int uid, OccupyVeinReq? req)
        {
            if (!Guid.TryParse(req?.OwnerId, out Guid ownerId)) throw new ShardsException(ShardsErrorCode.VeinNotFound);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineVeinDTO vein = await ctx.MineVein.Include(v => v.Mine!.Owner)
                    .FirstOrDefaultAsync(v => v.Mine!.Owner!.PublicId == ownerId && v.Mine.MineNumber == req.MineNumber)
                    ?? throw new ShardsException(ShardsErrorCode.VeinNotFound);

                if (vein.Mine!.PlayerId == player.Id) throw new ShardsException(ShardsErrorCode.OwnVein);

                bool occupied = rules.IsVeinOccupied(vein);
                if (occupied && vein.OccupantId != player.Id) throw new ShardsException(ShardsErrorCode.VeinOccupied);

                if (!occupied)
                {
                    if (!rules.CanReopenVein(vein)) throw new ShardsException(ShardsErrorCode.VeinRecovering);

                    // só entra pela taxa que viu na tela; a diferença vale para mais e para menos
                    if ((req.FeePercent ?? 0) != vein.FeePercent) throw new ShardsException(ShardsErrorCode.VeinFeeChanged);

                    // sai da mina anterior, mesmo com a vaga vencida: ela ainda guarda o OccupantId. No mesmo SaveChanges, o EF
                    // grava a liberação antes, porque conhece o índice único de OccupantId
                    if (await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id) is { } previous) rules.ReleaseVein(previous);

                    rules.OccupyVein(vein, player.Id, vein.Mine.ProductionType);
                    await ctx.SaveChangesAsync();
                }

                return new OccupyVeinRes { Current = mapper.ToVeinRes(vein)! };
            });
        }

        public Task<MineVeinRes> MineAsync(int uid, int times)
        {
            ValidateTimes(times);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineVeinDTO? vein = await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id);
                if (vein is null || !rules.IsVeinOccupied(vein)) throw new ShardsException(ShardsErrorCode.NoVein);

                int mined = Math.Min(times, rules.VeinRemaining(vein));
                MineVeinRes res = await DigToInventoryAsync(ctx, player, vein.OccupantOre!.Value, mined, vein);

                rules.SpendVein(vein, mined);
                res.Depleted = vein.Remaining <= 0;
                if (res.Depleted) rules.ReleaseVein(vein);
                res.Current = mapper.ToVeinRes(vein);

                await ctx.SaveChangesAsync();
                return res;
            });
        }

        public Task<MineVeinRes> MineAbandonedAsync(int uid, int times)
        {
            ValidateTimes(times);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                MineVeinDTO? current = await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id);
                if ((current is not null && rules.IsVeinOccupied(current)) || await OpenVeins(ctx, player.Id).AnyAsync())
                    throw new ShardsException(ShardsErrorCode.AbandonedMineClosed);

                MineVeinRes res = await DigToInventoryAsync(ctx, player, rules.Balance.Veins.AbandonedProduction, times);

                await ctx.SaveChangesAsync();
                return res;
            });
        }

        public Task<bool> LeaveAsync(int uid) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            if (await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id) is not { } vein) return false;

            rules.ReleaseVein(vein);
            await ctx.SaveChangesAsync();
            return true;
        });

        private void ValidateTimes(int times)
        {
            int max = rules.Balance.Energy.MaxMinesPerRequest;
            if (times < 1 || times > max) throw new ShardsException(ShardsErrorCode.InvalidTimes, $"times deve ficar entre 1 e {max}.");
        }

        /// <summary>As minas de outros jogadores que este pode ocupar agora, com o dono.</summary>
        private IQueryable<OpenVein> OpenVeins(ShardsDbctx ctx, int playerId, OreType? ore = null) =>
            rules.OpenVeins(ctx.MineVein
                .Include(v => v.Mine!.Owner)
                .Where(v => v.Mine!.PlayerId != playerId && (ore == null || v.Mine.ProductionType == ore)));

        /// <summary>
        /// Minera com energia e entrega os drops direto no inventário, sem passar pelo vagonete. Por isso o que eles valem para as diárias,
        /// o Colecionador e a coleção conta aqui, e não na coleta. Com vein, a taxa da mina sai dos drops. Quem chama grava.
        /// </summary>
        private async Task<MineVeinRes> DigToInventoryAsync(ShardsDbctx ctx, PlayerDTO player, OreType production, int times, MineVeinDTO? vein = null)
        {
            DateTime now = rules.UtcNow;
            int cost = times * rules.Balance.Energy.CostPerMine;
            DigResult dig = await ActiveMining.DigAsync(ctx, rules, player, rules.GetProduction(production), times);

            // o jogador só recebe, e só ganha a carta, do que sobra da taxa; o XP e as diárias contam tudo o que ele minerou
            SortedDictionary<OreType, int> fee = vein is null ? [] : rules.ChargeVeinFee(vein, dig.BaseOres);
            Dictionary<OreType, int> received = dig.Drops
                .Select(d => KeyValuePair.Create(d.Key, d.Value - fee.GetValueOrDefault(d.Key)))
                .Where(d => d.Value > 0).ToDictionary();

            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
            foreach ((OreType ore, int quantity) in received)
                InventoryItemService.Add(ctx, inventory, player.Id, ore, quantity);

            await CollectionTracker.RecordRawAsync(ctx, rules, player.Id, received.Keys, now);

            List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> changedMissions = MissionTracker.AdvanceChanged(missions, MissionType.FirstPickaxe, cost, now);
            changedMissions.AddRange(MissionTracker.CompleteSatisfiedChanged(missions, [MissionType.Collector], new MissionFacts(Inventory: inventory), now));

            List<DailyMissionDTO> today = await ShardsQueries.GetDailyAsync(ctx, player.Id, rules.DailyDay);
            List<DailyMissionDTO> changedDaily = DailyTracker.AdvanceChanged(today, DailyTracker.OreProgress(dig.Drops, rules.GemOres).Append((DailyMissionType.Energy, cost)), now);

            return new MineVeinRes
            {
                Mined = times,
                Drops = ShardsMapper.ToOreAmountsRes(received),
                Fee = ShardsMapper.ToOreAmountsRes(fee),
                DoubleDrops = dig.DoubleDrops,
                XpGained = dig.XpGained,
                LevelUp = dig.LevelUp,
                Player = mapper.ToPlayerRes(player),
                Inventory = mapper.ToInventoryRes(inventory),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                DailyMissions = changedDaily.Select(mapper.ToDailyMissionRes).ToList(),
            };
        }
    }
}
