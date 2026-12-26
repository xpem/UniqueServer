using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    public interface IPotionService
    {
        /// <summary>Cria poções misturando gemas brutas (instantâneo, sem risco e sem limite diário). Exige a skill Alchemy no nível da receita.</summary>
        Task<BrewRes> BrewAsync(int uid, string? type, int times);

        /// <summary>
        /// Usa 1 poção guardada: soma energia até o teto de cada barra e gasta um uso do dia de cada barra que ela recupera.
        /// Recusada sem gastar nada se faltar uso em alguma delas ou se todas já estiverem cheias.
        /// </summary>
        Task<UsePotionRes> UseAsync(int uid, string? type);
    }

    public class PotionService(IDbContextFactory<ShardsDbctx> dbFactory, GameRules rules, ShardsMapper mapper) : IPotionService
    {
        public Task<BrewRes> BrewAsync(int uid, string? type, int times)
        {
            PotionRecipeOptions recipe = FindRecipe(type);

            int maxTimes = rules.Balance.Energy.MaxMinesPerRequest;
            if (times < 1 || times > maxTimes)
                throw new ShardsException(ShardsErrorCode.InvalidTimes, $"times deve ficar entre 1 e {maxTimes}.");

            List<(OreType Ore, int Quantity)> cost = recipe.Cost.Select(c => (c.Ore, c.Quantity * times)).ToList();

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);

                int skillLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.Alchemy);
                if (skillLevel < recipe.Level) throw new ShardsException(ShardsErrorCode.PotionLocked);

                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
                InventoryItemService.Remove(inventory, cost);

                List<PotionDTO> potions = await ShardsQueries.GetPotionsAsync(ctx, player.Id);
                PotionDTO? potion = potions.FirstOrDefault(p => p.PotionType == recipe.Type);
                if (potion is null)
                {
                    potion = new PotionDTO { PlayerId = player.Id, PotionType = recipe.Type };
                    potions.Add(potion);
                    ctx.Potion.Add(potion);
                }
                potion.Quantity += times;

                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(
                    missions, [MissionType.FirstBrew, MissionType.AncestralBrew], new MissionFacts(Potions: potions), now);

                List<DailyMissionDTO> today = await ShardsQueries.GetDailyAsync(ctx, player.Id, rules.DailyDay);
                List<DailyMissionDTO> changedDaily = DailyTracker.AdvanceChanged(today, DailyMissionType.Brew, times, now);

                await ctx.SaveChangesAsync();

                return new BrewRes
                {
                    Brewed = new BrewedPotionRes { Type = recipe.Type, Quantity = times },
                    Spent = cost.Select(c => new InventoryItemRes { OreType = c.Ore, Stage = ItemStage.Raw, Quantity = c.Quantity }).ToList(),
                    Inventory = mapper.ToInventoryDetailRes(inventory),
                    Potions = mapper.ToPotionsStateRes(player, potions, inventory, skillLevel),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                    DailyMissions = changedDaily.Select(mapper.ToDailyMissionRes).ToList(),
                };
            });
        }

        public Task<UsePotionRes> UseAsync(int uid, string? type)
        {
            PotionRecipeOptions recipe = FindRecipe(type);

            return ConcurrencyRetry.RunAsync(async () =>
            {
                await using ShardsDbctx ctx = await dbFactory.CreateDbContextAsync();
                DateTime now = rules.UtcNow;

                PlayerDTO player = await ShardsQueries.GetPlayerAsync(ctx, uid);
                List<PotionDTO> potions = await ShardsQueries.GetPotionsAsync(ctx, player.Id);

                PotionDTO? potion = potions.FirstOrDefault(p => p.PotionType == recipe.Type);
                if (potion is null || potion.Quantity < 1) throw new ShardsException(ShardsErrorCode.PotionNotOwned);

                (int energyLeft, int exploreLeft) = rules.PotionUsesLeft(player);
                if ((recipe.Energy > 0 && energyLeft < 1) || (recipe.ExploreEnergy > 0 && exploreLeft < 1))
                    throw new ShardsException(ShardsErrorCode.PotionDailyLimit);

                // regenera antes de somar; o relógio devolvido preserva o resto parcial do próximo ponto
                EnergyState energy = rules.RegenerateMainEnergy(player);
                EnergyState explore = rules.RegenerateExploreEnergy(player);
                int energyGained = Math.Min(recipe.Energy, player.MaxEnergy - energy.Energy);
                int exploreGained = Math.Min(recipe.ExploreEnergy, player.ExploreMaxEnergy - explore.Energy);
                if (energyGained <= 0 && exploreGained <= 0) throw new ShardsException(ShardsErrorCode.EnergyFull);

                player.Energy = energy.Energy + energyGained;
                player.LastEnergyUpdateUtc = energy.LastUpdateUtc;
                player.ExploreEnergy = explore.Energy + exploreGained;
                player.LastExploreEnergyUpdateUtc = explore.LastUpdateUtc;

                rules.SpendPotionUses(player, recipe);
                player.UpdatedAt = now;
                potion.Quantity--;

                List<PlayerMissionDTO> missions = await ShardsQueries.GetMissionsAsync(ctx, player.Id);
                List<PlayerMissionDTO> changedMissions = MissionTracker.CompleteSatisfiedChanged(
                    missions, [MissionType.FirstPotion], new MissionFacts(PotionDay: player.PotionDay), now);

                List<InventoryItemDTO> inventory = await ShardsQueries.GetInventoryAsync(ctx, player.Id);
                int skillLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.Alchemy);

                await ctx.SaveChangesAsync();

                return new UsePotionRes
                {
                    Type = recipe.Type,
                    EnergyGained = energyGained,
                    ExploreEnergyGained = exploreGained,
                    Player = mapper.ToPlayerRes(player),
                    Potions = mapper.ToPotionsStateRes(player, potions, inventory, skillLevel),
                    Missions = changedMissions.Select(mapper.ToMissionRes).ToList(),
                };
            });
        }

        private PotionRecipeOptions FindRecipe(string? type)
        {
            PotionType parsed = ShardsErrors.ParsePotion(type);
            return rules.Balance.Potions.Recipes.FirstOrDefault(r => r.Type == parsed) ?? throw new ShardsException(ShardsErrorCode.InvalidPotion);
        }
    }
}
