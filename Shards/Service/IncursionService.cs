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
    public interface IIncursionService
    {
        /// <summary>
        /// Envia o golem: a carga sai do inventário e o resultado é calculado e gravado na hora, câmara por câmara. O jogador só recebe
        /// na coleta. Com Preview, só calcula (nada é gravado).
        /// </summary>
        Task<SendIncursionRes> SendAsync(int uid, int incursionId, SendIncursionReq? req);

        /// <summary>Sugere uma carga com o que o jogador tem. Não grava nada; o resultado é sempre aceito pelo envio.</summary>
        Task<SuggestIncursionRes> SuggestAsync(int uid, int incursionId);

        /// <summary>
        /// Encerra uma incursão em andamento. Valem as câmaras já concluídas; da atual perde-se só o custo fixo de quartzo.
        /// O golem fica à espera da coleta.
        /// </summary>
        Task<RecallIncursionRes> RecallAsync(int uid, int incursionId);

        /// <summary>Entrega prêmios, XP e sobras de uma incursão terminada e libera o golem. Vale também para a de semana passada.</summary>
        Task<CollectIncursionRes> CollectAsync(int uid, int incursionId);
    }

    public class IncursionService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IIncursionService
    {
        public Task<SendIncursionRes> SendAsync(int uid, int incursionId, SendIncursionReq? req)
        {
            // o corpo é validado antes de abrir o banco
            int maxStacks = rules.Balance.Incursions.MaxStacks;
            List<GemStack> attackers = GemStackParser.Parse(req?.Attackers, maxStacks, ShardsErrorCode.InvalidSupplies);
            List<GemStack> defenders = GemStackParser.Parse(req?.Defenders, maxStacks, ShardsErrorCode.InvalidSupplies);
            int quartz = req?.Quartz ?? 0;
            if (quartz < 0) throw new ShardsException(ShardsErrorCode.InvalidSupplies, "O quartzo não pode ser negativo.");
            bool preview = req?.Preview == true;
            List<GemStack> gems = SumByGem(attackers.Concat(defenders));

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                IncursionDTO incursion = await GetAsync(ctx, player.Id, incursionId);
                IncursionRouteOptions route = await RequireAvailableAsync(ctx, incursion);

                int gemAttackLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.GemAttack);
                int capacity = rules.GolemCapacityFor(await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.GolemCapacity));
                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
                List<IncursionDTO> visible = await ShardsQueries.GetIncursionsAsync(ctx, player.Id, rules.GameWeek);

                IncursionOutcome outcome = IncursionCombat.Resolve(rules, route, incursion.Chambers, quartz, attackers, defenders, gemAttackLevel);
                List<GemStack> gemsLeft = SumByGem(outcome.AttackersLeft.Concat(outcome.DefendersLeft));
                long load = gems.Sum(g => (long)g.Quantity);

                // o que impediria o envio real; na prévia vira blocker em vez de erro
                ShardsErrorCode? blocker = null;
                if (visible.Any(i => i.SentAtUtc is not null && i.CollectedAtUtc is null)) blocker = ShardsErrorCode.GolemBusy;
                else if (load > capacity) blocker = ShardsErrorCode.GolemOverloaded;
                else if (InventoryItemService.QuantityOf(inventory, OreType.Quartz) < quartz
                    || gems.Any(g => InventoryItemService.QuantityOf(inventory, g.Ore, g.Stage) < g.Quantity)) blocker = ShardsErrorCode.NotEnoughResources;
                else if (outcome.ChambersCleared == 0) blocker = ShardsErrorCode.InvalidSupplies;

                if (blocker is not null && !preview) throw new ShardsException(blocker.Value);

                List<PlayerMissionDTO> changedMissions = [];
                DateTime endsAt = now.AddMinutes(outcome.ChambersCleared * route.ChamberMinutes);

                if (!preview)
                {
                    InventoryItemService.Remove(inventory, [(OreType.Quartz, quartz)]);
                    foreach (GemStack gem in gems) InventoryItemService.RemoveStage(inventory, gem.Ore, gem.Stage, gem.Quantity);

                    incursion.SentAtUtc = now;
                    incursion.EndsAtUtc = endsAt;
                    incursion.EndReason = outcome.EndReason;
                    incursion.ChambersCleared = outcome.ChambersCleared;
                    incursion.Quartz = quartz;
                    incursion.XpPerChamber = route.XpPerChamber;
                    AddGems(incursion, 0, gemsLeft);

                    foreach (ChamberOutcome result in outcome.Chambers.Where(c => c.Cleared))
                    {
                        result.Chamber.Fuel = result.Fuel;
                        result.Chamber.CounterFuel = result.CounterFuel;
                        result.Chamber.EndsAtUtc = now.AddMinutes(result.Chamber.Number * route.ChamberMinutes);
                        AddGems(incursion, result.Chamber.Number, SumByGem(result.AttackersUsed.Concat(result.DefendersUsed)));
                    }

                    player.UpdatedAt = now;

                    changedMissions = MissionTracker.CompleteSatisfiedChanged(
                        await ShardsQueries.GetMissionsAsync(ctx, player.Id), [MissionType.FirstIncursion], new MissionFacts(Incursions: [incursion]), now);

                    await ctx.SaveChangesAsync();
                }

                return new SendIncursionRes
                {
                    Preview = preview,
                    CanConfirm = blocker is null,
                    Blocker = blocker?.ToString(),
                    ChambersCleared = outcome.ChambersCleared,
                    EndReason = outcome.EndReason,
                    EndsAtUtc = endsAt,
                    XpGained = outcome.ChambersCleared * route.XpPerChamber,
                    Load = (int)Math.Min(int.MaxValue, load),
                    Capacity = capacity,
                    Chambers = outcome.Chambers.Select(c => new IncursionChamberResultRes
                    {
                        Number = c.Chamber.Number,
                        Cleared = c.Cleared,
                        Fuel = c.Fuel,
                        CounterFuel = c.CounterFuel,
                        AttackersUsed = c.AttackersUsed.Select(ShardsMapper.ToGemStackRes).ToList(),
                        DefendersUsed = c.DefendersUsed.Select(ShardsMapper.ToGemStackRes).ToList(),
                        Reward = new OreAmountRes { OreType = c.Chamber.Ore, Quantity = c.Chamber.Reward },
                    }).ToList(),
                    Leftovers = ToLeftoversRes(outcome.QuartzLeft, gemsLeft),
                    Inventory = mapper.ToInventoryDetailRes(inventory),
                    Incursions = await ToStateAsync(ctx, player.Id, visible),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }

        public async Task<SuggestIncursionRes> SuggestAsync(int uid, int incursionId)
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            IncursionDTO incursion = await GetAsync(ctx, player.Id, incursionId);
            IncursionRouteOptions route = await RequireAvailableAsync(ctx, incursion);
            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);

            List<GemStack> gems = inventory
                .Where(i => i.Stage != ItemStage.Raw && i.Quantity > 0)
                .Select(i => new GemStack(i.OreType, i.Stage, i.Quantity))
                .ToList();

            IncursionLoad load = IncursionAdvisor.Suggest(
                rules, route, incursion.Chambers, InventoryItemService.QuantityOf(inventory, OreType.Quartz), gems,
                rules.GolemCapacityFor(await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.GolemCapacity)),
                await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.GemAttack));

            return new SuggestIncursionRes
            {
                Quartz = load.Quartz,
                Attackers = load.Attackers.Select(ShardsMapper.ToGemStackRes).ToList(),
                Defenders = load.Defenders.Select(ShardsMapper.ToGemStackRes).ToList(),
            };
        }

        public Task<RecallIncursionRes> RecallAsync(int uid, int incursionId) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            IncursionDTO incursion = await GetAsync(ctx, player.Id, incursionId);
            if (rules.StatusOf(incursion) != IncursionStatus.Running) throw new ShardsException(ShardsErrorCode.IncursionNotRunning);

            incursion.ChambersCleared = incursion.Chambers.Count(c => rules.IsCleared(incursion, c));
            incursion.EndsAtUtc = rules.UtcNow;
            incursion.EndReason = IncursionEndReason.Recalled;
            await ctx.SaveChangesAsync();

            return new RecallIncursionRes
            {
                Incursions = await ToStateAsync(ctx, player.Id, await ShardsQueries.GetIncursionsAsync(ctx, player.Id, rules.GameWeek)),
            };
        });

        public Task<CollectIncursionRes> CollectAsync(int uid, int incursionId) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
            DateTime now = rules.UtcNow;

            PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
            IncursionDTO incursion = await GetAsync(ctx, player.Id, incursionId);

            IncursionStatus status = rules.StatusOf(incursion);
            if (status == IncursionStatus.Running) throw new ShardsException(ShardsErrorCode.IncursionNotFinished);
            if (status != IncursionStatus.Finished) throw new ShardsException(ShardsErrorCode.IncursionNotRunning);

            await ctx.Entry(incursion).Collection(i => i.Gems).LoadAsync();

            // o token xmin da incursão garante que duas coletas simultâneas paguem uma vez só
            incursion.CollectedAtUtc = now;

            SortedDictionary<OreType, int> rewards = [];
            foreach (IncursionChamberDTO chamber in incursion.Chambers.Where(c => c.Number <= incursion.ChambersCleared))
                rewards[chamber.Ore] = rewards.GetValueOrDefault(chamber.Ore) + chamber.Reward;

            int quartzLeft = QuartzLeft(incursion);
            List<GemStack> gemsLeft = SumByGem(incursion.Gems
                .Where(g => g.Chamber == 0 || g.Chamber > incursion.ChambersCleared)
                .Select(g => new GemStack(g.Ore, g.Stage, g.Quantity)));

            List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
            foreach ((OreType ore, int quantity) in rewards) InventoryItemService.Add(ctx, inventory, player.Id, ore, quantity);

            // as sobras já eram do jogador: voltam sem contar para coleção, missões ou diárias
            InventoryItemService.Add(ctx, inventory, player.Id, OreType.Quartz, quartzLeft);
            foreach (GemStack gem in gemsLeft) InventoryItemService.Add(ctx, inventory, player.Id, gem.Ore, gem.Quantity, gem.Stage);

            await CollectionTracker.RecordRawAsync(ctx, rules, player.Id, rewards.Keys, now);

            int xpGained = incursion.ChambersCleared * incursion.XpPerChamber;
            XpResult xp = rules.AddExperience(player.Level, player.Experience, xpGained);
            player.Level = xp.Level;
            player.Experience = xp.Experience;
            player.SkillPoints += xp.LevelsGained;
            player.UpdatedAt = now;

            List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(
                await ShardsQueries.GetMissionsAsync(ctx, player.Id), [MissionType.RouteCleared], new MissionFacts(Incursions: [incursion]), now);

            await ctx.SaveChangesAsync();

            return new CollectIncursionRes
            {
                Rewards = rewards.Select(r => new OreAmountRes { OreType = r.Key, Quantity = r.Value }).ToList(),
                Leftovers = ToLeftoversRes(quartzLeft, gemsLeft),
                XpGained = xpGained,
                LevelUp = xp.LevelsGained > 0,
                ChambersCleared = incursion.ChambersCleared,
                EndReason = incursion.EndReason!.Value,
                Player = mapper.ToPlayerRes(player),
                Inventory = mapper.ToInventoryDetailRes(inventory),
                Incursions = await ToStateAsync(ctx, player.Id, await ShardsQueries.GetIncursionsAsync(ctx, player.Id, rules.GameWeek)),
                Collection = mapper.ToCollectionRes(await ShardsQueries.GetCollectionAsync(ctx, player.Id)),
                Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
            };
        });

        private static async Task<IncursionDTO> GetAsync(ShardsDbctx ctx, int playerId, int incursionId) =>
            await ctx.Incursion.Include(i => i.Chambers).FirstOrDefaultAsync(i => i.Id == incursionId && i.PlayerId == playerId)
            ?? throw new ShardsException(ShardsErrorCode.IncursionNotFound);

        /// <summary>Confere se a rota ainda pode ser iniciada (não foi feita, é desta semana e a skill permite) e devolve a configuração dela.</summary>
        private async Task<IncursionRouteOptions> RequireAvailableAsync(ShardsDbctx ctx, IncursionDTO incursion)
        {
            IncursionStatus status = rules.StatusOf(incursion);
            if (status == IncursionStatus.Expired) throw new ShardsException(ShardsErrorCode.IncursionExpired);
            if (status != IncursionStatus.Available) throw new ShardsException(ShardsErrorCode.IncursionAlreadyDone);

            int skillLevel = await ShardsQueries.GetSkillLevelAsync(ctx, incursion.PlayerId, SkillType.Incursions);
            if (incursion.Route > skillLevel) throw new ShardsException(ShardsErrorCode.IncursionLocked);

            return rules.FindRoute(incursion.Route)
                ?? throw new InvalidOperationException($"Rota {incursion.Route} de incursão não configurada.");
        }

        private async Task<IncursionsStateRes> ToStateAsync(ShardsDbctx ctx, int playerId, List<IncursionDTO> visible) => mapper.ToIncursionsStateRes(
            visible,
            await ShardsQueries.GetSkillLevelAsync(ctx, playerId, SkillType.Incursions),
            await ShardsQueries.GetSkillLevelAsync(ctx, playerId, SkillType.GolemCapacity));

        /// <summary>O quartzo levado menos o gasto nas câmaras vencidas e, se o golem foi chamado de volta, o custo fixo da câmara em andamento.</summary>
        private static int QuartzLeft(IncursionDTO incursion)
        {
            int spent = incursion.Chambers.Where(c => c.Number <= incursion.ChambersCleared).Sum(c => c.Fuel + c.CounterFuel);
            if (incursion.EndReason == IncursionEndReason.Recalled)
                spent += incursion.Chambers.Where(c => c.Number == incursion.ChambersCleared + 1).Sum(c => c.Fuel);

            return incursion.Quartz - spent;
        }

        private static void AddGems(IncursionDTO incursion, int chamber, IEnumerable<GemStack> gems) => incursion.Gems.AddRange(
            gems.Select(g => new IncursionGemDTO { Chamber = chamber, Ore = g.Ore, Stage = g.Stage, Quantity = g.Quantity }));

        private static IncursionLeftoversRes ToLeftoversRes(int quartz, IEnumerable<GemStack> gems) =>
            new() { Quartz = quartz, Gems = gems.Select(ShardsMapper.ToGemStackRes).ToList() };

        /// <summary>A mesma gema nas duas listas conta junta. Satura em int.MaxValue, que nenhum inventário cobre.</summary>
        internal static List<GemStack> SumByGem(IEnumerable<GemStack> stacks) => stacks
            .GroupBy(g => (g.Ore, g.Stage))
            .Select(g => new GemStack(g.Key.Ore, g.Key.Stage, (int)Math.Min(int.MaxValue, g.Sum(x => (long)x.Quantity))))
            .ToList();
    }
}
