using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Rules;
using Shards.Service;

namespace ShardsTests
{
    [TestClass]
    public class PotionTests : ShardsServiceTestBase
    {
        private PotionService Potions => new(Db, Rules, new ShardsMapper(Rules));

        private async Task ChangeAsync(Func<Shards.Repo.ShardsDbctx, PlayerDTO, Task> change)
        {
            await using var ctx = Db.CreateDbContext();
            await change(ctx, await ctx.Player.SingleAsync());
            await ctx.SaveChangesAsync();
        }

        private Task SetPlayerAsync(Action<PlayerDTO> change) => ChangeAsync((_, player) => { change(player); return Task.CompletedTask; });

        private Task SetSkillAsync(SkillType type, int level) => ChangeAsync((ctx, player) =>
        {
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = type, Level = level });
            return Task.CompletedTask;
        });

        private Task GivePotionAsync(PotionType type, int quantity = 1) => ChangeAsync((ctx, player) =>
        {
            ctx.Potion.Add(new PotionDTO { PlayerId = player.Id, PotionType = type, Quantity = quantity });
            return Task.CompletedTask;
        });

        private Task SetEnergyAsync(int energy, int explore, int secondsAgo = 0) => SetPlayerAsync(p =>
        {
            p.Energy = energy;
            p.ExploreEnergy = explore;
            p.LastEnergyUpdateUtc = p.LastExploreEnergyUpdateUtc = Rules.UtcNow.AddSeconds(-secondsAgo);
        });

        private async Task<int> RawAsync(OreType ore)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.InventoryItem.Where(i => i.OreType == ore && i.Stage == ItemStage.Raw).SumAsync(i => i.Quantity);
        }

        private async Task<int> StoredAsync(PotionType type)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.Potion.Where(p => p.PotionType == type).SumAsync(p => p.Quantity);
        }

        private static async Task AssertFailsAsync(ShardsErrorCode code, Func<Task> action) =>
            Assert.AreEqual(code, (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code);

        // ---- criar

        [TestMethod]
        public async Task Brew_SpendsTheMixtureTimesN_AndStacksThePotions()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Alchemy, 1);
            await GiveOresAsync(OreType.Ruby, 200);
            await GiveOresAsync(OreType.Sapphire, 180);

            var res = await Potions.BrewAsync(7, "Mining", 2);

            Assert.AreEqual(2, res.Brewed.Quantity);
            Assert.AreEqual(80, await RawAsync(OreType.Ruby));
            Assert.AreEqual(60, await RawAsync(OreType.Sapphire));
            Assert.AreEqual(120, res.Spent.Single(s => s.OreType == OreType.Ruby).Quantity);

            var again = await Potions.BrewAsync(7, "mining", 1);
            var item = again.Potions.Items.Single(p => p.Type == PotionType.Mining);
            Assert.AreEqual(3, item.Quantity);
            Assert.IsTrue(item.SkillAllows);
            Assert.IsFalse(item.CanAfford, "sobraram 20 rubis");
        }

        [TestMethod]
        public async Task Brew_MissingOneGem_OrOnlyCutGems_ChargesNothing()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Alchemy, 1);
            await GiveOresAsync(OreType.Ruby, 500);
            await GiveOresAsync(OreType.Sapphire, 59);
            await ChangeAsync((ctx, player) =>
            {
                ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = player.Id, OreType = OreType.Sapphire, Stage = ItemStage.Polished, Quantity = 100 });
                return Task.CompletedTask;
            });

            await AssertFailsAsync(ShardsErrorCode.NotEnoughResources, () => Potions.BrewAsync(7, "Mining", 1));

            Assert.AreEqual(500, await RawAsync(OreType.Ruby));
            Assert.AreEqual(0, await StoredAsync(PotionType.Mining));
        }

        [TestMethod]
        public async Task Brew_NeedsTheSkillLevelOfTheRecipe()
        {
            await SeedPlayerAsync();
            foreach (OreType ore in new[] { OreType.Ruby, OreType.Sapphire, OreType.Emerald }) await GiveOresAsync(ore, 500);

            await AssertFailsAsync(ShardsErrorCode.PotionLocked, () => Potions.BrewAsync(7, "Mining", 1));
            await SetSkillAsync(SkillType.Alchemy, 1);
            await AssertFailsAsync(ShardsErrorCode.PotionLocked, () => Potions.BrewAsync(7, "Explore", 1));

            Assert.AreEqual(500, await RawAsync(OreType.Sapphire));
        }

        [TestMethod]
        public async Task InvalidInputs_AreRejected()
        {
            foreach (string? bad in new[] { null, "", "1", "Nope" })
            {
                await AssertFailsAsync(ShardsErrorCode.InvalidPotion, () => Potions.BrewAsync(7, bad, 1));
                await AssertFailsAsync(ShardsErrorCode.InvalidPotion, () => Potions.UseAsync(7, bad));
            }
            await AssertFailsAsync(ShardsErrorCode.InvalidTimes, () => Potions.BrewAsync(7, "Mining", 0));
            await AssertFailsAsync(ShardsErrorCode.InvalidTimes, () => Potions.BrewAsync(7, "Mining", 101));
            await AssertFailsAsync(ShardsErrorCode.PlayerNotFound, () => Potions.UseAsync(99, "Mining"));
        }

        // ---- usar

        [TestMethod]
        public async Task Use_AddsToTheRegeneratedEnergy_AndKeepsThePartialClock()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining, 2);
            int perPoint = Balance.Energy.SecondsPerPoint;
            await SetEnergyAsync(10, 72, secondsAgo: 5 * perPoint + 100);

            var res = await Potions.UseAsync(7, "Mining");

            Assert.AreEqual(50, res.EnergyGained);
            Assert.AreEqual(0, res.ExploreEnergyGained);
            Assert.AreEqual(65, res.Player.Energy, "10 + 5 regenerados + 50");
            Assert.AreEqual(Rules.UtcNow.AddSeconds(perPoint - 100), res.Player.NextEnergyAtUtc);
            Assert.AreEqual(1, await StoredAsync(PotionType.Mining));
            Assert.AreEqual(0, res.Potions.EnergyUsesLeft);
            Assert.AreEqual(1, res.Potions.ExploreUsesLeft);
        }

        [TestMethod]
        public async Task Use_StopsAtTheCap_IncludingTheOneRaisedBySkill()
        {
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining);
            await SetPlayerAsync(p => p.MaxEnergy = 130);
            await SetEnergyAsync(100, 72);

            var res = await Potions.UseAsync(7, "Mining");

            Assert.AreEqual(30, res.EnergyGained);
            Assert.AreEqual(130, res.Player.Energy);
        }

        [TestMethod]
        public async Task Use_FullBar_IsRefused_AndKeepsThePotionAndTheUse()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining);
            await SetEnergyAsync(100, 0);

            await AssertFailsAsync(ShardsErrorCode.EnergyFull, () => Potions.UseAsync(7, "Mining"));

            Assert.AreEqual(1, await StoredAsync(PotionType.Mining));
            Assert.AreEqual(1, (await Players.GetStateAsync(7)).Potions.EnergyUsesLeft);
        }

        [TestMethod]
        public async Task Use_StopsAtTheDailyLimit_AndTheOtherBarStaysFree()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining, 2);
            await GivePotionAsync(PotionType.Explore, 1);
            await SetEnergyAsync(0, 0);

            await Potions.UseAsync(7, "Mining");
            await AssertFailsAsync(ShardsErrorCode.PotionDailyLimit, () => Potions.UseAsync(7, "Mining"));
            Assert.AreEqual(24, (await Potions.UseAsync(7, "Explore")).ExploreEnergyGained);

            Assert.AreEqual(1, await StoredAsync(PotionType.Mining));
        }

        [TestMethod]
        public async Task Use_ThreeTimesPerBarPerDay_WithTheRealConfig()
        {
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining, 3);
            await GivePotionAsync(PotionType.Ancestral, 1);

            for (int left = 2; left >= 0; left--)
            {
                await SetEnergyAsync(0, 0);
                var res = await Potions.UseAsync(7, "Mining");
                Assert.AreEqual(50, res.EnergyGained);
                Assert.AreEqual(left, res.Potions.EnergyUsesLeft);
                Assert.AreEqual(3, res.Potions.ExploreUsesLeft, "a outra barra tem os usos dela");
            }

            await AssertFailsAsync(ShardsErrorCode.PotionDailyLimit, () => Potions.UseAsync(7, "Ancestral"));
        }

        [TestMethod]
        public async Task Use_TheLimitReturnsAtTheGameDay_NotAtUtcMidnight()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Mining, 2);
            await SetEnergyAsync(0, 0);
            await Potions.UseAsync(7, "Mining");

            Time.Now = new DateTimeOffset(Start.Date.AddDays(1).AddHours(2)); // 02:00 UTC: ainda é o mesmo dia do jogo
            await SetEnergyAsync(0, 0);
            await AssertFailsAsync(ShardsErrorCode.PotionDailyLimit, () => Potions.UseAsync(7, "Mining"));

            Time.Now = Time.Now.AddHours(1);
            Assert.AreEqual(1, (await Players.GetStateAsync(7)).Potions.EnergyUsesLeft);
            Assert.AreEqual(0, (await Potions.UseAsync(7, "Mining")).Potions.EnergyUsesLeft);
        }

        [TestMethod]
        public async Task Ancestral_FillsBothBars_AndSpendsBothUses()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Ancestral);
            await GivePotionAsync(PotionType.Explore);
            await SetEnergyAsync(100, 10);

            var res = await Potions.UseAsync(7, "Ancestral");

            Assert.AreEqual(0, res.EnergyGained, "uma barra cheia não impede");
            Assert.AreEqual(36, res.ExploreEnergyGained);
            Assert.AreEqual(0, res.Potions.EnergyUsesLeft);
            await AssertFailsAsync(ShardsErrorCode.PotionDailyLimit, () => Potions.UseAsync(7, "Explore"));
        }

        [TestMethod]
        public async Task Ancestral_IsRefused_WhenOneBarHasNoUseLeft()
        {
            Balance.Potions.UsesPerBarPerDay = 1;
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Ancestral);
            await GivePotionAsync(PotionType.Mining);
            await SetEnergyAsync(0, 0);

            await Potions.UseAsync(7, "Mining");

            await AssertFailsAsync(ShardsErrorCode.PotionDailyLimit, () => Potions.UseAsync(7, "Ancestral"));
            Assert.AreEqual(1, await StoredAsync(PotionType.Ancestral));
        }

        [TestMethod]
        public async Task Use_WithoutThePotion_IsRefused()
        {
            await SeedPlayerAsync();
            await SetEnergyAsync(0, 0);
            await AssertFailsAsync(ShardsErrorCode.PotionNotOwned, () => Potions.UseAsync(7, "Mining"));

            await GivePotionAsync(PotionType.Mining, 0);
            await AssertFailsAsync(ShardsErrorCode.PotionNotOwned, () => Potions.UseAsync(7, "Mining"));
        }

        // ---- estado, skill e balanceamento

        [TestMethod]
        public async Task State_ListsTheRecipes_EvenWithoutTheSkill()
        {
            await SeedPlayerAsync();

            var potions = (await Players.GetStateAsync(7)).Potions;

            CollectionAssert.AreEqual(new[] { PotionType.Mining, PotionType.Explore, PotionType.Ancestral }, potions.Items.Select(p => p.Type).ToArray());
            Assert.IsTrue(potions.Items.All(p => !p.SkillAllows && !p.CanAfford && p.Quantity == 0));
            Assert.AreEqual(Rules.NextDailyResetUtc, potions.ResetsAtUtc);
            Assert.IsTrue(potions.Items.All(p => p.Cost.All(c => c.OreType != OreType.Quartz)), "poção não cobra quartzo");
        }

        [TestMethod]
        public async Task AlchemySkill_FollowsItsRequirements()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(p => { p.Level = 20; p.SkillPoints = 5; });

            await AssertFailsAsync(ShardsErrorCode.SkillLocked, () => Skills.DistributeAsync(7, "Alchemy"));
            await SetSkillAsync(SkillType.Workshop, 1);
            await Skills.DistributeAsync(7, "Alchemy");
            await AssertFailsAsync(ShardsErrorCode.SkillLocked, () => Skills.DistributeAsync(7, "Alchemy"));
            await SetSkillAsync(SkillType.Deposits, 3);
            await Skills.DistributeAsync(7, "Alchemy");
            await Skills.DistributeAsync(7, "Alchemy");
            await AssertFailsAsync(ShardsErrorCode.SkillMaxLevel, () => Skills.DistributeAsync(7, "Alchemy"));
        }

        [TestMethod]
        public void MiningEnergyPotions_CostMoreGemsThanTheEnergyCanYield()
        {
            double doubleDrop = 1 + Rules.DoubleDropChance(Balance.DoubleDrop.MaxLevel);
            double gemShare = Balance.Productions.Max(p => p.Drops.Where(d => d.Ore != OreType.Quartz).Sum(d => d.Chance) / p.Drops.Sum(d => d.Chance));

            foreach (PotionRecipeOptions recipe in Balance.Potions.Recipes.Where(r => r.Energy > 0))
            {
                int mined = recipe.Cost.Where(c => Rules.GemOres.Contains(c.Ore)).Sum(c => c.Quantity);
                Assert.IsTrue(mined > recipe.Energy / Balance.Energy.CostPerMine * doubleDrop * gemShare, $"{recipe.Type}: ciclo infinito de gemas");
            }
        }

        [TestMethod]
        public void Validator_RejectsBrokenRecipes()
        {
            var validator = new GameBalanceOptionsValidator();
            Assert.IsTrue(validator.Validate(null, Balance).Succeeded);

            var recipes = Balance.Potions.Recipes;
            recipes[0].Cost.RemoveAt(1);
            recipes[1].ExploreEnergy = 0;
            recipes[2].Level = 5;
            Balance.Potions.UsesPerBarPerDay = 0;

            string failures = string.Join("|", validator.Validate(null, Balance).Failures!);
            foreach (string part in new[] { "2 minérios diferentes", "recuperar alguma energia", "níveis devem ir de 1 a 3", "UsesPerBarPerDay" })
                StringAssert.Contains(failures, part);
        }

        // ---- missões

        [TestMethod]
        public async Task Missions_FollowTheActions()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.AlchemyTraining);
            await SetSkillAsync(SkillType.Workshop, 1);
            await SetPlayerAsync(p => { p.Level = 10; p.SkillPoints = 1; });
            await GiveOresAsync(OreType.Ruby, 60);
            await GiveOresAsync(OreType.Sapphire, 60);

            Assert.AreEqual(MissionType.AlchemyTraining, (await Skills.DistributeAsync(7, "Alchemy")).Missions.Single().Type);
            await Missions.ClaimAsync(7, "AlchemyTraining");

            Assert.AreEqual(MissionType.FirstBrew, (await Potions.BrewAsync(7, "Mining", 1)).Missions.Single().Type);
            await Missions.ClaimAsync(7, "FirstBrew");

            await SetEnergyAsync(0, 0);
            var used = (await Potions.UseAsync(7, "Mining")).Missions.Single();
            Assert.AreEqual(MissionType.FirstPotion, used.Type);
            Assert.AreEqual(MissionStatus.Completed, used.Status);
        }

        [TestMethod]
        public async Task Missions_AreBornCompleted_ForWhoAlreadyDidIt_EvenWithNoPotionLeft()
        {
            await SeedPlayerAsync();
            await GivePotionAsync(PotionType.Ancestral, 0);
            await SetPlayerAsync(p => p.PotionDay = Rules.DailyDay.AddDays(-9));

            await SeedChainAsync(MissionType.AlchemyTraining, MissionStatus.Completed);
            Assert.AreEqual(MissionStatus.Completed, (await Missions.ClaimAsync(7, "AlchemyTraining")).Missions.Single(m => m.Type == MissionType.FirstBrew).Status);
            Assert.AreEqual(MissionStatus.Completed, (await Missions.ClaimAsync(7, "FirstBrew")).Missions.Single(m => m.Type == MissionType.FirstPotion).Status);

            // jogador antigo, já depois de GolemCapacityTraining: recebe a nova no state
            await SeedChainAsync(MissionType.GolemCapacityTraining, MissionStatus.Claimed);
            Assert.AreEqual(MissionStatus.Completed, (await Players.GetStateAsync(7)).Missions.Single(m => m.Type == MissionType.AncestralBrew).Status);
        }

        [TestMethod]
        public async Task AncestralBrew_IgnoresTheOtherPotions()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.AncestralBrew);
            await SetSkillAsync(SkillType.Alchemy, 3);
            foreach (OreType ore in new[] { OreType.Ruby, OreType.Sapphire, OreType.Emerald, OreType.Amethyst }) await GiveOresAsync(ore, 200);

            Assert.AreEqual(0, (await Potions.BrewAsync(7, "Mining", 1)).Missions.Count);
            Assert.AreEqual(MissionType.AncestralBrew, (await Potions.BrewAsync(7, "Ancestral", 1)).Missions.Single().Type);
        }

        [TestMethod]
        [DataRow(0, 60, false, DisplayName = "sem a skill")]
        [DataRow(1, 59, false, DisplayName = "sem gemas")]
        [DataRow(1, 60, true, DisplayName = "dá para criar")]
        public async Task DailyBrew_IsOnlyDrawnWhenItCanBeDone_AndAdvances(int skill, int gems, bool expected)
        {
            Balance.Daily.MissionsPerDay = 99; // sem sorteio: entram todas as elegíveis
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Alchemy, skill);
            await GiveOresAsync(OreType.Ruby, 60);
            await GiveOresAsync(OreType.Sapphire, gems);
            await SeedChainAsync(MissionType.Specialization);

            Assert.AreEqual(expected, (await Players.GetStateAsync(7)).Daily!.Missions.Any(m => m.Type == DailyMissionType.Brew));
            if (!expected) return;

            var daily = (await Potions.BrewAsync(7, "Mining", 1)).DailyMissions.Single();
            Assert.AreEqual(DailyMissionType.Brew, daily.Type);
            Assert.AreEqual(MissionStatus.Completed, daily.Status);
        }
    }
}
