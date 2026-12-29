using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IPlayerService
    {
        /// <summary>Estado completo do jogador. Cria o jogador (com a Mina 1, o veio dela e a Missão 1) no primeiro acesso.</summary>
        Task<ShardsStateRes> GetStateAsync(int uid);
    }

    /// <summary>
    /// Os serviços do Shards usam o IDbContextFactory direto, e não repositórios por entidade como os outros módulos:
    /// cada comando do jogo grava Player, Mine, Inventory e Mission no mesmo SaveChanges (atomicidade e xmin).
    /// </summary>
    public class PlayerService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IPlayerService
    {
        public Task<ShardsStateRes> GetStateAsync(int uid) => ConcurrencyRetry.RunAsync(async () =>
        {
            await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();

            PlayerDTO player = await FindOrCreatePlayerAsync(ctx, uid);

            // persiste a energia regenerada; com a energia já cheia não há o que gravar
            EnergyState energy = rules.RegenerateMainEnergy(player);
            if (energy.Energy != player.Energy)
            {
                player.Energy = energy.Energy;
                player.LastEnergyUpdateUtc = energy.LastUpdateUtc;
                player.UpdatedAt = rules.UtcNow;
                await ctx.SaveChangesAsync();
            }

            var skills = await ctx.PlayerSkill.AsNoTracking().Where(s => s.PlayerId == player.Id).ToListAsync();
            var inventory = await ctx.InventoryItem.AsNoTracking().Where(i => i.PlayerId == player.Id).ToListAsync();
            var mines = await ctx.Mine.AsNoTracking().Include(m => m.Vein!.Occupant).Where(m => m.PlayerId == player.Id).ToListAsync();
            var missions = await ctx.PlayerMission.AsNoTracking().Where(m => m.PlayerId == player.Id).ToListAsync();

            // minas criadas depois da migration e antes da publicação dos veios ainda não têm o veio
            List<MineDTO> withoutVein = mines.Where(m => m.Vein is null).ToList();
            if (withoutVein.Count > 0)
            {
                foreach (MineDTO mine in withoutVein)
                {
                    MineVeinDTO vein = rules.NewVein();
                    vein.MineId = mine.Id;
                    ctx.MineVein.Add(vein);
                    mine.Vein = vein;
                }

                await ctx.SaveChangesAsync();
            }

            MineVeinDTO? currentVein = await ShardsQueries.GetPlayerVeinAsync(ctx, player.Id);

            // missões novas do catálogo chegam a quem já resgatou a anterior (só grava quando falta alguma)
            var potions = await ShardsQueries.GetPotionsAsync(ctx, player.Id);
            var attacked = await ShardsQueries.GetAttackedDepositsAsync(ctx, player.Id);
            var sent = await ShardsQueries.GetSentIncursionsAsync(ctx, player.Id);
            List<PlayerMissionDTO> created = MissionTracker.CreateMissingNext(missions, player.Id, new MissionFacts(skills, mines, inventory, attacked, potions, player.PotionDay, sent), rules.UtcNow);
            if (created.Count > 0)
            {
                ctx.PlayerMission.AddRange(created);
                await ctx.SaveChangesAsync();
                missions.AddRange(created);
            }

            int alchemyLevel = skills.Where(s => s.SkillType == SkillType.Alchemy).Select(s => s.Level).FirstOrDefault();
            PotionsStateRes potionsState = mapper.ToPotionsStateRes(player, potions, inventory, alchemyLevel);

            // missões diárias: criadas de forma preguiçosa na primeira leitura do dia (depois da Missão 1 resgatada)
            DailyStateRes? daily = null;
            if (DailyTracker.IsUnlocked(missions))
            {
                DateOnly day = rules.DailyDay;
                List<DailyMissionDTO> today = await ShardsQueries.GetDailyAsync(ctx, player.Id, day);

                var facts = new DailyFacts(
                    HasGemMine: mines.Any(m => m.ProductionType != OreType.Quartz),
                    WorkshopLevel: skills.Where(s => s.SkillType == SkillType.Workshop).Select(s => s.Level).FirstOrDefault(),
                    HasExtractableDeposit: attacked.Any(d => rules.CanExtractPoints(d, DailyMissionCatalog.Get(DailyMissionType.Explore).Goal)),
                    CanBrewPotion: potionsState.Items.Any(p => p.SkillAllows && p.CanAfford));

                List<DailyMissionDTO> createdDaily = DailyTracker.CreateMissingToday(today, player.Id, day, rules.Balance.Daily.MissionsPerDay, facts, rules.UtcNow);
                if (createdDaily.Count > 0)
                {
                    ctx.DailyMission.AddRange(createdDaily);
                    await ctx.SaveChangesAsync();
                    today.AddRange(createdDaily);
                }

                daily = mapper.ToDailyStateRes(player, today, day);
            }

            // depósitos: a skill Deposits libera; as ofertas da semana nascem na primeira leitura da semana. Quem já tem depósito aberto
            // (atacado) continua vendo e usando, mesmo sem a skill
            DepositsStateRes? deposits = null;
            int depositsLevel = skills.Where(s => s.SkillType == SkillType.Deposits).Select(s => s.Level).FirstOrDefault();
            DateOnly week = rules.GameWeek;
            List<DepositDTO> rows = await ShardsQueries.GetDepositsAsync(ctx, player.Id, week);

            if (DepositTracker.IsUnlocked(depositsLevel))
            {
                List<DepositDTO> createdDeposits = DepositTracker.CreateMissing(rows.Where(d => d.WeekStart == week).ToList(), player.Id, week, rules, rules.UtcNow, depositsLevel);
                if (createdDeposits.Count > 0)
                {
                    ctx.Deposit.AddRange(createdDeposits);
                    await ctx.SaveChangesAsync();
                    rows.AddRange(createdDeposits);
                }
            }

            if (DepositTracker.IsUnlocked(depositsLevel) || rows.Any(d => d.Status == DepositStatus.Open))
                deposits = mapper.ToDepositsStateRes(rows, inventory, depositsLevel);

            var cards = await ctx.CollectionCard.AsNoTracking().Where(c => c.PlayerId == player.Id).ToListAsync();

            // incursões: a skill Incursions libera; as rotas da semana nascem na primeira leitura da semana
            IncursionsStateRes? incursions = null;
            int incursionsLevel = skills.Where(s => s.SkillType == SkillType.Incursions).Select(s => s.Level).FirstOrDefault();
            if (IncursionTracker.IsUnlocked(incursionsLevel))
            {
                List<IncursionDTO> routes = await ShardsQueries.GetIncursionsAsync(ctx, player.Id, week);
                HashSet<OreType> missingOres = rules.Balance.Ores.Select(o => o.Ore).Except(cards.Select(c => c.OreType)).ToHashSet();

                List<IncursionDTO> createdRoutes = IncursionTracker.CreateMissing(routes.Where(i => i.WeekStart == week).ToList(), player.Id, week, rules, rules.UtcNow, missingOres);
                if (createdRoutes.Count > 0)
                {
                    ctx.Incursion.AddRange(createdRoutes);
                    await ctx.SaveChangesAsync();
                    routes.AddRange(createdRoutes);
                }

                int capacityLevel = skills.Where(s => s.SkillType == SkillType.GolemCapacity).Select(s => s.Level).FirstOrDefault();
                incursions = mapper.ToIncursionsStateRes(routes, incursionsLevel, capacityLevel);
            }

            return mapper.ToStateRes(player, skills, inventory, mines, missions, potionsState, cards, currentVein, daily, deposits, incursions);
        });

        private async Task<PlayerDTO> FindOrCreatePlayerAsync(ShardsDbctx ctx, int uid)
        {
            PlayerDTO? player = await ctx.Player.FirstOrDefaultAsync(p => p.UserId == uid);
            if (player is not null) return player;

            try
            {
                return await CreatePlayerAsync(ctx, uid);
            }
            catch (DbUpdateException ex) when (ConcurrencyRetry.IsUniqueViolation(ex))
            {
                // duas requisições do primeiro acesso ao mesmo tempo: a outra criou primeiro (índice único em UserId)
                ctx.ChangeTracker.Clear();

                return await ctx.Player.FirstOrDefaultAsync(p => p.UserId == uid) ?? throw new InvalidOperationException(
                    $"Falha ao criar o jogador do usuário {uid}.", ex);
            }
        }

        /// <summary>Cria Player + Mina 1 + Missão 1 numa transação.</summary>
        private async Task<PlayerDTO> CreatePlayerAsync(ShardsDbctx ctx, int uid)
        {
            DateTime now = rules.UtcNow;
            MineOptions firstMine = rules.GetMine(1);

            PlayerDTO? created = null;

            await ctx.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                ctx.ChangeTracker.Clear();
                await using var tx = await ctx.Database.BeginTransactionAsync();

                var player = new PlayerDTO
                {
                    UserId = uid,
                    CreatedAt = now,
                    UpdatedAt = now,
                    Energy = rules.Balance.Energy.MaxEnergy,
                    MaxEnergy = rules.Balance.Energy.MaxEnergy,
                    LastEnergyUpdateUtc = now,
                    ExploreEnergy = rules.Balance.Explore.MaxEnergy,
                    ExploreMaxEnergy = rules.Balance.Explore.MaxEnergy,
                    LastExploreEnergyUpdateUtc = now,
                };
                ctx.Player.Add(player);
                await ctx.SaveChangesAsync();

                ctx.Mine.Add(new MineDTO
                {
                    PlayerId = player.Id,
                    MineNumber = firstMine.MineNumber,
                    CreatedAt = now,
                    CartCapacity = firstMine.CartCapacity,
                    OresPerMinute = firstMine.OresPerMinute,
                    LastCartCollectionUtc = now,
                    Vein = rules.NewVein(),
                });
                ctx.PlayerMission.Add(new PlayerMissionDTO
                {
                    PlayerId = player.Id,
                    MissionType = MissionCatalog.First.Type,
                    Status = MissionStatus.Active,
                });
                await ctx.SaveChangesAsync();

                await tx.CommitAsync();
                created = player;
            });

            return created!;
        }
    }
}
