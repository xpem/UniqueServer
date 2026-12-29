using Microsoft.EntityFrameworkCore;
using Shards.Model.Errors;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IPlayerMissionService
    {
        /// <summary>Resgata a recompensa de uma missão concluída e libera a próxima da cadeia. missionType é o nome da missão.</summary>
        Task<ClaimMissionRes> ClaimAsync(int uid, string? missionType);
    }

    public class PlayerMissionService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IPlayerMissionService
    {
        public Task<ClaimMissionRes> ClaimAsync(int uid, string? missionType)
        {
            MissionType type = ShardsErrors.ParseMissionType(missionType);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);

                PlayerMissionDTO mission = missions.FirstOrDefault(m => m.MissionType == type)
                    ?? throw new ShardsException(ShardsErrorCode.MissionNotFound);

                if (mission.Status == MissionStatus.Claimed) throw new ShardsException(ShardsErrorCode.MissionAlreadyClaimed);
                if (mission.Status != MissionStatus.Completed) throw new ShardsException(ShardsErrorCode.MissionNotCompleted);

                // recompensa: o token xmin da missão garante que dois resgates simultâneos paguem uma vez só
                MissionDefinition definition = MissionCatalog.Get(type);

                XpResult xp = rules.AddExperience(player.Level, player.Experience, definition.Reward.Xp);
                player.Level = xp.Level;
                player.Experience = xp.Experience;
                player.SkillPoints += xp.LevelsGained;
                player.UpdatedAt = now;

                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
                foreach (var ore in definition.Reward.Ores)
                    InventoryItemService.Add(ctx, inventory, player.Id, ore.Ore, ore.Quantity);
                await CollectionTracker.RecordRawAsync(ctx, rules, player.Id, definition.Reward.Ores.Select(o => o.Ore), now);

                mission.Status = MissionStatus.Claimed;
                mission.ClaimedAt = now;

                List<PlayerMissionDTO> changedMissions = [mission];

                // libera a próxima missão da cadeia (já concluída, se o jogador já tiver feito o que ela pede)
                if (MissionCatalog.Next(type) is not null)
                {
                    List<PlayerSkillDTO> skills = await ctx.PlayerSkill.AsNoTracking().Where(s => s.PlayerId == player.Id).ToListAsync();
                    List<MineDTO> mines = await ctx.Mine.AsNoTracking().Include(m => m.Vein).Where(m => m.PlayerId == player.Id).ToListAsync();

                    List<DepositDTO> attacked = await ShardsQueries.GetAttackedDepositsAsync(ctx, player.Id);

                    List<PotionDTO> potions = await ShardsQueries.GetPotionsAsync(ctx, player.Id);

                    List<IncursionDTO> sent = await ShardsQueries.GetSentIncursionsAsync(ctx, player.Id);

                    List<PlayerMissionDTO> created = MissionTracker.CreateMissingNext(missions, player.Id, new MissionFacts(skills, mines, inventory, attacked, potions, player.PotionDay, sent), now);
                    ctx.PlayerMission.AddRange(created);
                    changedMissions.AddRange(created);
                }

                await ctx.SaveChangesAsync();

                return new ClaimMissionRes
                {
                    Rewards = mapper.ToMissionRes(mission).Reward,
                    LevelUp = xp.LevelsGained > 0,
                    Player = mapper.ToPlayerRes(player),
                    Inventory = mapper.ToInventoryRes(inventory),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }
    }
}
