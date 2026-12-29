using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Rules;

namespace ShardsTests
{
    [TestClass]
    public class EnergyRegenerationTests : GameRulesTestBase
    {
        [TestMethod]
        public void FullEnergy_ResetsTimestampToNow()
        {
            Time.Advance(TimeSpan.FromHours(10));

            var state = Rules.RegenerateEnergy(100, 100, Start, Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(100, state.Energy);
            Assert.AreEqual(Time.Now.UtcDateTime, state.LastUpdateUtc);
        }

        [TestMethod]
        public void LessThanOnePoint_DoesNotChangeAnything()
        {
            Time.Advance(TimeSpan.FromSeconds(215));

            var state = Rules.RegenerateEnergy(50, 100, Start, Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(50, state.Energy);
            Assert.AreEqual(Start, state.LastUpdateUtc);
        }

        [TestMethod]
        public void PartialRemainder_IsPreserved()
        {
            // 500 s = 2 pontos (432 s) + 68 s de resto
            Time.Advance(TimeSpan.FromSeconds(500));

            var state = Rules.RegenerateEnergy(10, 100, Start, Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(12, state.Energy);
            Assert.AreEqual(Start.AddSeconds(432), state.LastUpdateUtc);
        }

        [TestMethod]
        public void RepeatedChecks_DoNotLoseOrCreateEnergy()
        {
            // consultar a cada 100 s durante 432 s totais deve render exatamente 2 pontos
            int energy = 10;
            DateTime last = Start;

            for (int i = 0; i < 4; i++)
            {
                Time.Advance(TimeSpan.FromSeconds(100));
                (energy, last) = Rules.RegenerateEnergy(energy, 100, last, Balance.Energy.SecondsPerPoint);
            }
            Time.Advance(TimeSpan.FromSeconds(32));
            (energy, last) = Rules.RegenerateEnergy(energy, 100, last, Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(12, energy);
        }

        [TestMethod]
        public void EnoughTimeToFill_CapsAtMaxAndStartsFromNow()
        {
            Time.Advance(TimeSpan.FromHours(6));

            var state = Rules.RegenerateEnergy(0, 100, Start, Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(100, state.Energy);
            Assert.AreEqual(Time.Now.UtcDateTime, state.LastUpdateUtc);
        }

        [TestMethod]
        public void ClockSkew_FutureTimestamp_DoesNotRegenerate()
        {
            var state = Rules.RegenerateEnergy(20, 100, Start.AddMinutes(5), Balance.Energy.SecondsPerPoint);

            Assert.AreEqual(20, state.Energy);
            Assert.AreEqual(Start.AddMinutes(5), state.LastUpdateUtc);
        }

        [TestMethod]
        public void NextEnergyAt_IsNullWhenFull_OtherwiseOnePointAhead()
        {
            Assert.IsNull(Rules.NextEnergyAtUtc(100, 100, Start, Balance.Energy.SecondsPerPoint));
            Assert.AreEqual(Start.AddSeconds(216), Rules.NextEnergyAtUtc(99, 100, Start, Balance.Energy.SecondsPerPoint));
        }
    }

    [TestClass]
    public class ExperienceTests : GameRulesTestBase
    {
        [TestMethod]
        public void Curve_MatchesPlan()
        {
            int[] expected = [0, 15, 45, 90, 150, 225];

            for (int level = 0; level < expected.Length; level++)
                Assert.AreEqual(expected[level], Rules.XpForLevel(level), $"nível {level}");
        }

        [TestMethod]
        public void LevelForXp_RespectsThresholds()
        {
            Assert.AreEqual(0, Rules.LevelForXp(0));
            Assert.AreEqual(0, Rules.LevelForXp(14));
            Assert.AreEqual(1, Rules.LevelForXp(15));
            Assert.AreEqual(1, Rules.LevelForXp(44));
            Assert.AreEqual(2, Rules.LevelForXp(45));
            Assert.AreEqual(5, Rules.LevelForXp(225));
        }

        [TestMethod]
        public void AddExperience_CanGainMoreThanOneLevel()
        {
            var result = Rules.AddExperience(0, 10, 90);

            Assert.AreEqual(100, result.Experience);
            Assert.AreEqual(3, result.Level);
            Assert.AreEqual(3, result.LevelsGained);
        }

        [TestMethod]
        public void AddExperience_WithoutCrossingThreshold_KeepsLevel()
        {
            var result = Rules.AddExperience(0, 5, 5);

            Assert.AreEqual(0, result.Level);
            Assert.AreEqual(0, result.LevelsGained);
            Assert.AreEqual(10, result.Experience);
        }

        [TestMethod]
        public void XpToNextLevel_IsDistanceToNextThreshold()
        {
            Assert.AreEqual(15, Rules.XpToNextLevel(0, 0));
            Assert.AreEqual(5, Rules.XpToNextLevel(0, 10));
            Assert.AreEqual(30, Rules.XpToNextLevel(1, 15));
        }
    }

    [TestClass]
    public class CartTests : GameRulesTestBase
    {
        private const double Rate = 0.33;

        [TestMethod]
        public void JustCollected_IsEmpty()
        {
            Assert.AreEqual(0, Rules.CartAmount(100, Rate, Start));
        }

        [TestMethod]
        public void IsRoundedDown()
        {
            Time.Advance(TimeSpan.FromMinutes(10)); // 3,3 minérios

            Assert.AreEqual(3, Rules.CartAmount(100, Rate, Start));
        }

        [TestMethod]
        public void FloatingPoint_DoesNotLoseAnOre()
        {
            Time.Advance(TimeSpan.FromMinutes(100)); // 100 * 0.33 = 33 exatos

            Assert.AreEqual(33, Rules.CartAmount(100, Rate, Start));
        }

        [TestMethod]
        public void IsCappedAtCapacity()
        {
            Time.Advance(TimeSpan.FromDays(3));

            Assert.AreEqual(100, Rules.CartAmount(100, Rate, Start));
        }

        [TestMethod]
        public void ZeroRate_GeneratesNothing()
        {
            Time.Advance(TimeSpan.FromDays(1));

            Assert.AreEqual(0, Rules.CartAmount(100, 0, Start));
            Assert.IsNull(Rules.CartFullAtUtc(100, 0, Start));
        }

        [TestMethod]
        public void FutureTimestamp_IsEmpty()
        {
            Assert.AreEqual(0, Rules.CartAmount(100, Rate, Start.AddHours(1)));
        }

        [TestMethod]
        public void FullAt_IsCapacityOverRate()
        {
            DateTime? fullAt = Rules.CartFullAtUtc(100, Rate, Start);

            Assert.IsNotNull(fullAt);
            Assert.AreEqual(100 / Rate, (fullAt.Value - Start).TotalMinutes, 1e-6);
        }
    }

    [TestClass]
    public class DropAndSkillTests : GameRulesTestBase
    {
        [TestMethod]
        public void RollDrop_InitialMine_AlwaysDropsQuartz()
        {
            var production = Rules.GetProduction(OreType.Quartz);

            foreach (double roll in new[] { 0.0, 0.5, 0.849, 0.85, 0.9999999 })
            {
                Random.Value = roll;
                Assert.AreEqual(OreType.Quartz, Rules.RollDrop(production).Ore, $"sorteio {roll}");
            }
        }

        [TestMethod]
        public void RollDrop_WeightedTable_PicksByAccumulatedChance()
        {
            // a regra é genérica: tabelas com mais de um drop continuam funcionando (produções futuras)
            var production = new ProductionOptions
            {
                Focus = OreType.Quartz,
                Drops =
                [
                    new Shards.Model.Config.DropOptions { Ore = OreType.Quartz, Chance = 0.85, Xp = 1 },
                    new Shards.Model.Config.DropOptions { Ore = OreType.Ruby, Chance = 0.15, Xp = 3 },
                ],
            };

            Random.Value = 0.0;
            Assert.AreEqual(OreType.Quartz, Rules.RollDrop(production).Ore);

            Random.Value = 0.849;
            Assert.AreEqual(OreType.Quartz, Rules.RollDrop(production).Ore);

            Random.Value = 0.85;
            Assert.AreEqual(OreType.Ruby, Rules.RollDrop(production).Ore);

            Random.Value = 0.9999999;
            Assert.AreEqual(3, Rules.RollDrop(production).Xp);
        }

        [TestMethod]
        public void RollDrop_GivesConfiguredXp()
        {
            var production = Rules.GetProduction(OreType.Quartz);

            Random.Value = 0.0;
            Assert.AreEqual(1, Rules.RollDrop(production).Xp);

            Random.Value = 0.9;
            Assert.AreEqual(1, Rules.RollDrop(production).Xp);
        }

        [TestMethod]
        public void DoubleDropChance_ScalesWithLevelAndIsCapped()
        {
            Assert.AreEqual(0.0, Rules.DoubleDropChance(0), 1e-9);
            Assert.AreEqual(0.15, Rules.DoubleDropChance(1), 1e-9);
            Assert.AreEqual(0.30, Rules.DoubleDropChance(2), 1e-9);
            Assert.AreEqual(0.75, Rules.DoubleDropChance(5), 1e-9);
            Assert.AreEqual(0.75, Rules.DoubleDropChance(99), 1e-9, "acima do nível máximo não passa de 5 níveis");
            Assert.AreEqual(0.0, Rules.DoubleDropChance(-3), 1e-9);
        }

        [TestMethod]
        public void RollDoubleDrop_UsesChance()
        {
            Random.Value = 0.10;
            Assert.IsTrue(Rules.RollDoubleDrop(1));

            Random.Value = 0.20;
            Assert.IsFalse(Rules.RollDoubleDrop(1));

            Random.Value = 0.0;
            Assert.IsFalse(Rules.RollDoubleDrop(0), "sem a skill nunca há drop duplo");
        }
    }

    [TestClass]
    public class MinesAndConfigTests : GameRulesTestBase
    {
        [TestMethod]
        public void AppSettings_BalanceBindsWithoutDuplicates()
        {
            Assert.AreEqual(5, Balance.Mines.Count);
            Assert.AreEqual(0, Balance.Mines[0].UnlockCost.Count);
            Assert.AreEqual(1, Balance.Mines[1].UnlockCost.Count);

            Assert.AreEqual(4, Balance.Productions.Count);
            Assert.AreEqual(1, Balance.Productions.Single(p => p.Focus == OreType.Quartz).Drops.Count);
            Assert.AreEqual(2, Balance.Productions.Single(p => p.Focus == OreType.Sapphire).Drops.Count);
        }

        [TestMethod]
        public void AppSettings_MatchesPlanValues()
        {
            Assert.AreEqual(100, Balance.Energy.MaxEnergy);
            Assert.AreEqual(216, Balance.Energy.SecondsPerPoint);
            Assert.AreEqual(15, Balance.Experience.XpFirstLevel);

            var mine1 = Rules.GetMine(1);
            Assert.AreEqual(100, mine1.CartCapacity);
            Assert.AreEqual(0.33, mine1.OresPerMinute, 1e-9);

            foreach (var production in Balance.Productions)
                Assert.AreEqual(1.0, production.Drops.Sum(d => d.Chance), 1e-9, $"produção {production.Focus}");

            var gems = Balance.Productions.Where(p => p.Focus != OreType.Quartz).ToList();
            Assert.AreEqual(3, gems.Count);
            foreach (var gem in gems)
            {
                Assert.AreEqual(0.9, gem.Drops.Single(d => d.Ore == gem.Focus).Chance, 1e-9, $"{gem.Focus}: 90% da gema");
                Assert.AreEqual(0.1, gem.Drops.Single(d => d.Ore == OreType.Quartz).Chance, 1e-9, $"{gem.Focus}: 10% de quartzo");
            }

            Assert.AreEqual(0, Rules.GetProduction(OreType.Quartz).SwitchCost.Count, "voltar ao quartzo é de graça");
            Assert.AreEqual(150, Rules.GetProduction(OreType.Sapphire).SwitchCost.Single().Quantity);
            Assert.AreEqual(400, Rules.GetProduction(OreType.Ruby).SwitchCost.Single().Quantity);
            Assert.AreEqual(1000, Rules.GetProduction(OreType.Emerald).SwitchCost.Single().Quantity);

            var cost = Rules.GetMine(2).UnlockCost;
            Assert.AreEqual(200, cost.Single(c => c.Ore == OreType.Quartz).Quantity);
        }

        [TestMethod]
        public void GetNextMine_FollowsHighestOwned()
        {
            Assert.AreEqual(2, Rules.GetNextMine(1)?.MineNumber);
            Assert.AreEqual(3, Rules.GetNextMine(2)?.MineNumber);
            Assert.IsNull(Rules.GetNextMine(5));
        }

        [TestMethod]
        public void GetMine_Unknown_Throws()
        {
            Assert.ThrowsExactly<KeyNotFoundException>(() => Rules.GetMine(99));
        }
    }

    [TestClass]
    public class MissionCatalogTests
    {
        [TestMethod]
        public void Chain_FollowsPlanOrder()
        {
            Assert.AreEqual(MissionType.FirstPickaxe, MissionCatalog.First.Type);
            Assert.AreEqual(MissionType.Specialization, MissionCatalog.Next(MissionType.FirstPickaxe)?.Type);
            Assert.AreEqual(MissionType.OperationalExpansion, MissionCatalog.Next(MissionType.Specialization)?.Type);
            Assert.AreEqual(MissionType.CartTraining, MissionCatalog.Next(MissionType.OperationalExpansion)?.Type, "depois da mina 2, o vagonete");
            Assert.AreEqual(MissionType.CartUpgrade, MissionCatalog.Next(MissionType.CartTraining)?.Type);
            Assert.AreEqual(MissionType.DoubleDropTraining, MissionCatalog.Next(MissionType.CartUpgrade)?.Type, "e o drop duplo");
            Assert.AreEqual(MissionType.CartLevel2, MissionCatalog.Next(MissionType.NameMine)?.Type, "o vagonete antes da primeira gema");
            Assert.AreEqual(MissionType.FirstGem, MissionCatalog.Next(MissionType.CartLevel2)?.Type);
            Assert.AreEqual(MissionType.CartLevel3, MissionCatalog.Next(MissionType.FirstGem)?.Type, "e antes da segunda");
            Assert.AreEqual(MissionType.Diversification, MissionCatalog.Next(MissionType.CartLevel3)?.Type);
            Assert.AreEqual(MissionType.OpenWorkshop, MissionCatalog.Next(MissionType.Collector)?.Type, "a oficina só depois da renda de pé");
            Assert.AreEqual(MissionType.FirstAttack, MissionCatalog.Next(MissionType.OpenDeposits)?.Type);
            Assert.AreEqual(MissionType.Extractor, MissionCatalog.Next(MissionType.VaultOpened)?.Type);
            Assert.AreEqual(MissionType.AlchemyTraining, MissionCatalog.Next(MissionType.MaxEnergyTraining)?.Type, "a energia máxima e as poções preenchem a espera até os depósitos");
            Assert.AreEqual(MissionType.VeinTraining, MissionCatalog.Next(MissionType.FirstPotion)?.Type);
            Assert.AreEqual(MissionType.DepositDepleted, MissionCatalog.Next(MissionType.Extractor)?.Type);
            Assert.IsNull(MissionCatalog.Next(MissionType.CartLevel6), "a meta longa fecha a cadeia");
        }

        [TestMethod]
        public void Chain_ListsEveryMissionOnce_InTheExpectedOrder()
        {
            MissionType[] expected =
            [
                MissionType.FirstPickaxe, MissionType.Specialization, MissionType.OperationalExpansion, MissionType.CartTraining,
                MissionType.CartUpgrade, MissionType.DoubleDropTraining, MissionType.FullCart, MissionType.ThirdMine, MissionType.NameMine, MissionType.CartLevel2,
                MissionType.FirstGem, MissionType.CartLevel3, MissionType.Diversification, MissionType.DoubleLuck, MissionType.Collector,
                MissionType.OpenWorkshop, MissionType.FirstPolish, MissionType.PolishBatch, MissionType.FirstFacet, MissionType.FullSet, MissionType.FacetBatch,
                MissionType.MaxEnergyTraining, MissionType.AlchemyTraining, MissionType.FirstBrew, MissionType.FirstPotion, MissionType.VeinTraining, MissionType.VeinUpgrade, MissionType.OpenDeposits, MissionType.FirstAttack, MissionType.VaultOpened, MissionType.Extractor,
                MissionType.DepositDepleted, MissionType.GemAttackTraining, MissionType.MaxExploreTraining,
                MissionType.IncursionTraining, MissionType.FirstIncursion, MissionType.RouteCleared, MissionType.GolemCapacityTraining, MissionType.AncestralBrew, MissionType.CartLevel6,
            ];

            CollectionAssert.AreEqual(expected, MissionCatalog.All.Select(m => m.Type).ToArray());
            Assert.AreEqual(Enum.GetValues<MissionType>().Length, expected.Length);
            Assert.IsTrue(MissionCatalog.All.All(m => m.Goal > 0 && m.Reward.Xp >= 0));
        }

        [TestMethod]
        public void Chain_TheIncomeMissionsComeBeforeTheWorkshopAndTheDeposits()
        {
            var order = MissionCatalog.All.Select(m => m.Type).ToList();

            foreach (var early in new[] { MissionType.OperationalExpansion, MissionType.CartTraining, MissionType.DoubleDropTraining, MissionType.ThirdMine, MissionType.FirstGem, MissionType.CartLevel3 })
                Assert.IsTrue(order.IndexOf(early) < order.IndexOf(MissionType.OpenWorkshop), $"{early} deve vir antes da oficina");

            Assert.IsTrue(order.IndexOf(MissionType.OpenWorkshop) < order.IndexOf(MissionType.OpenDeposits));
            Assert.IsTrue(order.IndexOf(MissionType.FirstPolish) > order.IndexOf(MissionType.OpenWorkshop));
        }

        [TestMethod]
        public void EveryMissionType_HasDefinition()
        {
            foreach (MissionType type in Enum.GetValues<MissionType>())
                Assert.AreEqual(type, MissionCatalog.Get(type).Type);
        }

        [TestMethod]
        public void Goals_AndRewards_MatchPlan()
        {
            var m1 = MissionCatalog.Get(MissionType.FirstPickaxe);
            Assert.AreEqual(10, m1.Goal);
            Assert.AreEqual(15, m1.Reward.Xp);

            var m2 = MissionCatalog.Get(MissionType.Specialization);
            Assert.AreEqual(25, m2.Reward.Ores.Single(o => o.Ore == OreType.Quartz).Quantity);

            var m4 = MissionCatalog.Get(MissionType.FirstGem);
            Assert.AreEqual(1, m4.Goal);
            Assert.AreEqual(50, m4.Reward.Xp);

            int Quartz(MissionType type) => MissionCatalog.Get(type).Reward.Ores.Single(o => o.Ore == OreType.Quartz).Quantity;
            Assert.AreEqual(200, Quartz(MissionType.CartLevel2));
            Assert.AreEqual(150, Quartz(MissionType.FirstGem));
            Assert.AreEqual(600, Quartz(MissionType.Diversification));
            Assert.AreEqual(1000, Quartz(MissionType.Collector));
        }
    }
}
