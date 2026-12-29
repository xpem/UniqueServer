using Microsoft.EntityFrameworkCore;
using Shards.Model.Errors;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IPlayerSkillService
    {
        /// <summary>Gasta 1 ponto de habilidade para subir a skill 1 nível. skillType é o nome da skill (ex.: "DoubleDrop").</summary>
        Task<DistributeSkillRes> DistributeAsync(int uid, string? skillType);
    }

    public class PlayerSkillService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IPlayerSkillService
    {
        public Task<DistributeSkillRes> DistributeAsync(int uid, string? skillType)
        {
            SkillType type = ShardsErrors.ParseSkillType(skillType);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                List<PlayerSkillDTO> skills = await ctx.PlayerSkill.Where(s => s.PlayerId == player.Id).ToListAsync();

                PlayerSkillDTO? skill = skills.FirstOrDefault(s => s.SkillType == type);
                if ((skill?.Level ?? 0) >= rules.MaxSkillLevel(type)) throw new ShardsException(ShardsErrorCode.SkillMaxLevel);

                // pré-requisito do próximo nível (nível do jogador e outra skill), antes de olhar os pontos
                int nextLevel = (skill?.Level ?? 0) + 1;
                Dictionary<SkillType, int> owned = skills.ToDictionary(s => s.SkillType, s => s.Level);
                if (rules.RequirementFor(type, nextLevel) is { } requirement && !GameRules.RequirementMet(requirement, player.Level, owned))
                    throw new ShardsException(ShardsErrorCode.SkillLocked, DescribeRequirement(type, nextLevel, requirement));

                if (player.SkillPoints < 1) throw new ShardsException(ShardsErrorCode.NoSkillPoints);

                if (skill is null)
                {
                    skill = new PlayerSkillDTO { PlayerId = player.Id, SkillType = type };
                    skills.Add(skill);
                    ctx.PlayerSkill.Add(skill);
                }

                skill.Level++;
                rules.ApplyEnergyCap(player, type, skill.Level);
                player.SkillPoints--;
                player.UpdatedAt = now;

                // Missão 2: o primeiro ponto de habilidade distribuído
                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                List<PlayerMissionDTO> changedMissions = MissionTracker.AdvanceChanged(missions, MissionType.Specialization, 1, now);

                // missões de skill: concluem quando a skill chega ao nível pedido
                changedMissions.AddRange(MissionTracker.CompleteSatisfiedChanged(
                    missions,
                    [
                        MissionType.CartTraining, MissionType.DoubleDropTraining, MissionType.OpenWorkshop, MissionType.DoubleLuck, MissionType.OpenDeposits,
                        MissionType.MaxEnergyTraining, MissionType.GemAttackTraining, MissionType.MaxExploreTraining,
                        MissionType.AlchemyTraining, MissionType.IncursionTraining, MissionType.GolemCapacityTraining,
                        MissionType.VeinTraining,
                    ],
                    new MissionFacts(Skills: skills), now));

                await ctx.SaveChangesAsync();

                return new DistributeSkillRes
                {
                    Skills = mapper.ToSkillsRes(skills, player),
                    SkillPoints = player.SkillPoints,
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }

        private static string DescribeRequirement(SkillType skill, int level, SkillRequirementOptions requirement)
        {
            string text = $"{skill} nível {level} exige o nível {requirement.MinPlayerLevel} do jogador";
            if (requirement.RequiresSkill is { } required) text += $" e {required} no nível {requirement.RequiresSkillLevel}";
            return text + ".";
        }
    }
}
