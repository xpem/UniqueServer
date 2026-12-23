using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;

namespace ShardsTests
{
    [TestClass]
    public class EnergyCapSkillTests : ShardsServiceTestBase
    {
        /// <summary>Jogador no nível 20 com pontos sobrando e a skill Deposits, então nenhum pré-requisito trava.</summary>
        private async Task SeedReadyAsync(Action<PlayerDTO> change)
        {
            await SeedPlayerAsync();
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync();
            player.Level = 20;
            player.SkillPoints = 20;
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = SkillType.Deposits, Level = 1 });
            change(player);
            await ctx.SaveChangesAsync();
        }

        [TestMethod]
        public void AppSettings_Caps_MatchTheDecisions()
        {
            Assert.AreEqual(100, Rules.MaxEnergyFor(0));
            Assert.AreEqual(150, Rules.MaxEnergyFor(5));
            Assert.AreEqual(150, Rules.MaxEnergyFor(99), "não passa do nível máximo");
            Assert.AreEqual(72, Rules.MaxExploreEnergyFor(0));
            Assert.AreEqual(108, Rules.MaxExploreEnergyFor(6));

            var hard = Balance.Deposits.Tiers.Single(t => t.Tier == 3);
            Assert.IsTrue(Rules.MaxExploreEnergyFor(6) < hard.Defense * hard.CounterRatio * Balance.Combat.EnergyPerCounterPoint,
                "a barra cheia não paga sozinha o contra-ataque de um depósito difícil: as gemas de defesa continuam úteis");
        }

        [TestMethod]
        public async Task MaxEnergy_FullBar_RaisesOnlyTheCap_WithoutRetroactiveEnergy()
        {
            // barra cheia há 10 h: esse tempo não pode encher o espaço novo
            await SeedReadyAsync(p => { p.Energy = 100; p.LastEnergyUpdateUtc = Start; });
            Time.Advance(TimeSpan.FromHours(10));

            await Skills.DistributeAsync(7, "MaxEnergy");
            var player = (await Players.GetStateAsync(7)).Player;

            Assert.AreEqual(110, player.MaxEnergy);
            Assert.AreEqual(100, player.Energy);
            Assert.AreEqual(Rules.UtcNow.AddSeconds(216), player.NextEnergyAtUtc);
            Assert.AreEqual(216, player.SecondsPerEnergy, "o ritmo não muda");

            Time.Advance(TimeSpan.FromHours(10));
            Assert.AreEqual(110, (await Players.GetStateAsync(7)).Player.Energy);
        }

        [TestMethod]
        public async Task MaxEnergy_PartialBar_KeepsTheRegeneratedPointsAndTheRemainder()
        {
            await SeedReadyAsync(p => { p.Energy = 40; p.LastEnergyUpdateUtc = Start; });
            Time.Advance(TimeSpan.FromSeconds(2 * 216 + 100));

            await Skills.DistributeAsync(7, "MaxEnergy");
            var player = (await Players.GetStateAsync(7)).Player;

            Assert.AreEqual(42, player.Energy);
            Assert.AreEqual(Start.AddSeconds(3 * 216), player.NextEnergyAtUtc);
        }

        [TestMethod]
        public async Task MaxExploreEnergy_FullBar_RaisesOnlyItsOwnCap()
        {
            await SeedReadyAsync(p => { p.ExploreEnergy = 72; p.LastExploreEnergyUpdateUtc = Start; });
            Time.Advance(TimeSpan.FromDays(3));

            await Skills.DistributeAsync(7, "MaxExploreEnergy");
            var player = (await Players.GetStateAsync(7)).Player;

            Assert.AreEqual(78, player.ExploreMaxEnergy);
            Assert.AreEqual(72, player.ExploreEnergy);
            Assert.AreEqual(100, player.MaxEnergy, "a barra normal não muda");

            Time.Advance(TimeSpan.FromSeconds(1200));
            Assert.AreEqual(73, (await Players.GetStateAsync(7)).Player.ExploreEnergy);
        }

        [TestMethod]
        public async Task MaxLevels_ReachTheFinalCaps_AndThenStop()
        {
            await SeedReadyAsync(_ => { });

            for (int i = 0; i < 5; i++) await Skills.DistributeAsync(7, "MaxEnergy");
            for (int i = 0; i < 6; i++) await Skills.DistributeAsync(7, "MaxExploreEnergy");

            var state = await Players.GetStateAsync(7);
            Assert.AreEqual(150, state.Player.MaxEnergy);
            Assert.AreEqual(108, state.Player.ExploreMaxEnergy);
            Assert.AreEqual(9, state.Player.SkillPoints);

            foreach (string skill in new[] { "MaxEnergy", "MaxExploreEnergy" })
            {
                var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Skills.DistributeAsync(7, skill));
                Assert.AreEqual(ShardsErrorCode.SkillMaxLevel, ex.Code);
            }
        }

        [TestMethod]
        public async Task BelowTheRequiredLevel_IsLocked_AndTheCapStays()
        {
            await SeedReadyAsync(p => p.Level = 9);

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Skills.DistributeAsync(7, "MaxEnergy"));

            Assert.AreEqual(ShardsErrorCode.SkillLocked, ex.Code);
            Assert.AreEqual(100, (await Players.GetStateAsync(7)).Player.MaxEnergy);
        }

        [TestMethod]
        public async Task State_InformsThePointsPerLevel_OnlyForTheEnergySkills()
        {
            await SeedPlayerAsync();
            var skills = (await Players.GetStateAsync(7)).Skills;

            Assert.AreEqual(10, skills.Single(s => s.Type == SkillType.MaxEnergy).PointsPerLevel);
            Assert.AreEqual(6, skills.Single(s => s.Type == SkillType.MaxExploreEnergy).PointsPerLevel);
            Assert.AreEqual(2, skills.Count(s => s.PointsPerLevel is not null));
        }

        [TestMethod]
        public void Validator_RejectsBrokenNumbers()
        {
            Balance.MaxEnergySkill.MaxLevel = -1;
            Balance.MaxExploreEnergySkill.PointsPerLevel = 0;

            var failures = new GameBalanceOptionsValidator().Validate(null, Balance).Failures!.ToList();

            Assert.IsTrue(failures.Any(f => f.Contains("MaxEnergySkill.MaxLevel")));
            Assert.IsTrue(failures.Any(f => f.Contains("MaxExploreEnergySkill.PointsPerLevel")));
        }
    }
}
