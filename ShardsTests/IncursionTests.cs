using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Model.Rules;
using Shards.Service;

namespace ShardsTests
{
    [TestClass]
    public class IncursionConfigTests : GameRulesTestBase
    {
        private readonly GameBalanceOptionsValidator _validator = new();

        private void AssertInvalid(string fragment)
        {
            var result = _validator.Validate(null, Balance);
            Assert.IsTrue(result.Failed, fragment);
            Assert.IsTrue(result.Failures!.Any(f => f.Contains(fragment)), string.Join(" | ", result.Failures!));
        }

        [TestMethod]
        public void AppSettings_IsValid_AndMatchesTheDecisions()
        {
            Assert.IsTrue(_validator.Validate(null, Balance).Succeeded);

            Assert.AreEqual(3, Rules.MaxSkillLevel(SkillType.Incursions));
            Assert.AreEqual(3, Rules.MaxSkillLevel(SkillType.GolemCapacity));
            CollectionAssert.AreEqual(new[] { 20, 30, 40, 50, 50 }, Enumerable.Range(0, 5).Select(Rules.GolemCapacityFor).ToArray());

            CollectionAssert.AreEqual(new[] { 22, 26, 30 }, Enumerable.Range(1, 3).Select(l => Rules.RequirementFor(SkillType.Incursions, l)!.MinPlayerLevel).ToArray());
            CollectionAssert.AreEqual(new[] { 24, 28, 32 }, Enumerable.Range(1, 3).Select(l => Rules.RequirementFor(SkillType.GolemCapacity, l)!.MinPlayerLevel).ToArray());
            Assert.AreEqual(SkillType.Deposits, Rules.RequirementFor(SkillType.Incursions, 2)!.RequiresSkill);
            Assert.AreEqual(2, Rules.RequirementFor(SkillType.Incursions, 2)!.RequiresSkillLevel);
            Assert.AreEqual(SkillType.Incursions, Rules.RequirementFor(SkillType.GolemCapacity, 3)!.RequiresSkill);

            // 23, 47 e 75 horas
            CollectionAssert.AreEqual(new[] { 1380, 2820, 4500 }, Balance.Incursions.Routes.Select(r => r.ChamberMinutes * r.Defenses.Count).ToArray());
        }

        [TestMethod]
        public void Reward_FollowsTheOreValue()
        {
            Assert.AreEqual(500, Rules.IncursionReward(OreType.Sapphire, 25));
            Assert.AreEqual(333, Rules.IncursionReward(OreType.Ruby, 25));
            Assert.AreEqual(267, Rules.IncursionReward(OreType.Emerald, 40));
            Assert.AreEqual(183, Rules.IncursionReward(OreType.Amethyst, 55));
            Assert.ThrowsExactly<KeyNotFoundException>(() => Rules.IncursionReward(OreType.Quartz, 10));
        }

        [TestMethod]
        public void FirstRouteOf_FollowsTheRarity_AndQuartzNeverAppears()
        {
            Assert.IsNull(Rules.FirstRouteOf(OreType.Quartz));
            Assert.AreEqual(1, Rules.FirstRouteOf(OreType.Ruby));
            Assert.AreEqual(2, Rules.FirstRouteOf(OreType.Emerald));
            Assert.AreEqual(3, Rules.FirstRouteOf(OreType.Amethyst));
            Assert.AreEqual(1, Rules.FirstRouteOf(OreType.Agate));
            Assert.AreEqual(2, Rules.FirstRouteOf(OreType.Turquoise));
            Assert.AreEqual(3, Rules.FirstRouteOf(OreType.Citrine));
        }

        [TestMethod]
        public void IncursionExclusives_NeverAppearInDeposits_AndEachRouteHasOne()
        {
            var exclusives = Balance.Ores.Where(o => o.Incursion is not null).ToList();

            CollectionAssert.AreEquivalent(new[] { OreType.Turquoise, OreType.Agate, OreType.Citrine }, exclusives.Select(o => o.Ore).ToArray());
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, exclusives.Select(o => o.Incursion!.Tier).ToArray());
            foreach (var ore in exclusives)
            {
                Assert.IsNull(Rules.DepositOf(ore.Ore));
                Assert.IsFalse(Rules.DepositOres(int.MaxValue).Contains(ore), $"{ore.Ore}");
                Assert.IsFalse(Balance.Productions.Any(p => p.Drops.Any(d => d.Ore == ore.Ore)), $"{ore.Ore}");
            }
        }

        [TestMethod]
        public void Validator_RejectsBadExclusives()
        {
            var agate = Balance.Ores.Single(o => o.Ore == OreType.Agate);
            agate.Kind = OreKind.Gem;
            agate.Deposit = new OreDepositOptions { Tier = 1, Weight = 1, Value = 1 };
            agate.Incursion = new OreDrawOptions { Tier = 9, Weight = 0, Value = 0 };

            foreach (string fragment in new[] { "só um minério Exclusive", "já tem Deposit", "a faixa 9 não existe", "Incursion: Weight", "Incursion: Value" })
                AssertInvalid(fragment);
        }

        [TestMethod]
        public void Validator_RejectsBadRoutes()
        {
            Balance.Incursions.Routes[1].Route = 3;
            AssertInvalid("sem repetir nem pular");
        }

        [TestMethod]
        public void Validator_RejectsBadValues()
        {
            Balance.Incursions.PrizePerDefense = 0;
            Balance.Incursions.QuartzPerCounterPoint = -1;
            Balance.Incursions.MaxStacks = 0;
            Balance.Incursions.Capacity.Base = 0;
            Balance.Incursions.Capacity.PerLevel = -1;
            Balance.Incursions.Routes[0].Defenses = [];
            Balance.Incursions.Routes[1].Defenses = [10, 0];
            Balance.Incursions.Routes[1].ChamberMinutes = 0;
            Balance.Incursions.Routes[1].FuelPerChamber = 0;
            Balance.Incursions.Routes[1].CounterRatio = -0.1;
            Balance.Incursions.Routes[2].MaxTier = 9;

            foreach (string fragment in new[]
            {
                "PrizePerDefense", "QuartzPerCounterPoint", "Incursions.MaxStacks", "Capacity.Base", "Capacity.PerLevel", "Routes[1]: Defenses",
                "toda defesa", "ChamberMinutes", "FuelPerChamber", "CounterRatio", "MaxTier 9 não existe",
            }) AssertInvalid(fragment);
        }

        [TestMethod]
        public void Validator_RejectsARequirementAboveTheMaxLevel()
        {
            Balance.Incursions.Capacity.MaxLevel = 2;
            AssertInvalid("SkillRequirements[GolemCapacity 3]");
        }
    }

    [TestClass]
    public class IncursionDrawTests : GameRulesTestBase
    {
        private static readonly DateOnly Week = new(2026, 10, 3);
        private static readonly HashSet<OreType> None = [];

        private List<IncursionChamberDTO> Roll(int playerId, int route, DateOnly? week = null, HashSet<OreType>? missing = null) =>
            IncursionTracker.RollChambers(Rules, playerId, week ?? Week, Rules.FindRoute(route)!, missing ?? None);

        [TestMethod]
        public void Roll_IsDeterministic_AndChangesWithTheWeek()
        {
            string Key(int player, DateOnly week) => string.Join(",", Roll(player, 3, week).Select(c => c.Ore));

            Assert.AreEqual(Key(1, Week), Key(1, Week));
            Assert.IsTrue(Enumerable.Range(0, 20).Select(i => Key(1, Week.AddDays(7 * i))).Distinct().Count() > 10);
        }

        [TestMethod]
        public void Roll_RespectsTheRules_ForManyPlayers()
        {
            foreach (var route in Balance.Incursions.Routes)
            {
                HashSet<OreType> seen = [];
                for (int player = 1; player <= 400; player++)
                {
                    var chambers = Roll(player, route.Route);
                    CollectionAssert.AreEqual(route.Defenses, chambers.Select(c => c.Defense).ToList());
                    CollectionAssert.AreEqual(Enumerable.Range(1, route.Defenses.Count).ToList(), chambers.Select(c => c.Number).ToList());

                    for (int i = 0; i < chambers.Count; i++)
                    {
                        var c = chambers[i];
                        seen.Add(c.Ore);
                        Assert.AreNotEqual(OreType.Quartz, c.Ore);
                        Assert.IsTrue(Rules.IncursionDrawOf(c.Ore)!.Tier <= route.MaxTier);
                        Assert.AreEqual(Rules.IncursionReward(c.Ore, c.Defense), c.Reward);
                        if (i > 0) Assert.AreNotEqual(chambers[i - 1].Ore, c.Ore, "não repete a câmara anterior");
                    }

                    Assert.AreEqual(route.MaxTier, Rules.IncursionDrawOf(chambers[^1].Ore)!.Tier, "a última é da raridade da rota");
                }

                CollectionAssert.AreEquivalent(Rules.IncursionOres(route.MaxTier).Select(o => o.Ore).ToList(), seen.ToList(), "todos os minérios podem sair");
            }
        }

        [TestMethod]
        public void Roll_IsWeightedByRarity()
        {
            var first = Enumerable.Range(1, 3000).Select(p => Rules.IncursionDrawOf(Roll(p, 3)[0].Ore)!.Tier).ToList();
            double total = Rules.IncursionOres(3).Sum(o => Rules.IncursionDrawOf(o.Ore)!.Weight);

            foreach (int tier in new[] { 1, 2, 3 })
            {
                double expected = Rules.IncursionOres(3).Where(o => Rules.IncursionDrawOf(o.Ore)!.Tier == tier).Sum(o => Rules.IncursionDrawOf(o.Ore)!.Weight) / total;
                Assert.AreEqual(expected, first.Count(t => t == tier) / 3000.0, 0.04, $"raridade {tier}");
            }
        }

        [TestMethod]
        public void LastChamber_PrefersTheOreMissingFromTheCollection()
        {
            for (int player = 1; player <= 200; player++)
            {
                Assert.AreEqual(OreType.Amethyst, Roll(player, 3, missing: [OreType.Amethyst])[^1].Ore);
                Assert.AreEqual(3, Rules.IncursionDrawOf(Roll(player, 3, missing: [OreType.Ruby])[^1].Ore)!.Tier, "o que falta de outra raridade não conta");
            }
        }

        [TestMethod]
        public void LastChamber_MayRepeat_WhenItIsTheOnlyOption()
        {
            Balance.Ores.RemoveAll(o => (o.Incursion ?? o.Deposit) is { Tier: 1 } && o.Ore != OreType.Ruby);

            Assert.IsTrue(Roll(1, 1).All(c => c.Ore == OreType.Ruby));
        }

        [TestMethod]
        public void CreateMissing_CreatesOnlyWhatIsMissing()
        {
            var all = IncursionTracker.CreateMissing([], 1, Week, Rules, Start, None);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, all.Select(i => i.Route).ToArray());

            var rest = IncursionTracker.CreateMissing([all[1]], 1, Week, Rules, Start, None);
            CollectionAssert.AreEqual(new[] { 1, 3 }, rest.Select(i => i.Route).ToArray());
        }
    }

    [TestClass]
    public class IncursionCombatTests : GameRulesTestBase
    {
        private static GemStack Stack(OreType ore, ItemStage stage, int quantity) => new(ore, stage, quantity);

        private static List<IncursionChamberDTO> Chambers(params (OreType Ore, int Defense)[] items) =>
            items.Select((c, i) => new IncursionChamberDTO { Number = i + 1, Ore = c.Ore, Defense = c.Defense, Reward = 10 }).ToList();

        private IncursionOutcome Resolve(List<IncursionChamberDTO> chambers, int quartz, GemStack[] attackers, GemStack[]? defenders = null, int route = 1, int gemAttack = 0) =>
            IncursionCombat.Resolve(Rules, Rules.FindRoute(route)!, chambers, quartz, attackers, defenders ?? [], gemAttack);

        private int UnitsFor(OreType attacker, OreType target, int defense) => (int)Math.Ceiling(
            defense / DepositCombat.DamagePerUnit(Rules, Stack(attacker, ItemStage.Faceted, 1), Rules.ElementOf(target), 0) - 1e-9);

        [TestMethod]
        public void ClearsTheRoute_ChargesFuelAndCounter_AndReturnsTheLeftovers()
        {
            int perChamber = UnitsFor(OreType.Ruby, OreType.Ruby, 20);
            var outcome = Resolve(Chambers((OreType.Ruby, 20), (OreType.Ruby, 20)), 500, [Stack(OreType.Ruby, ItemStage.Faceted, 10)]);

            // contra-ataque: 20 x 0,05 = 1 ponto x 20 quartzos
            Assert.AreEqual(IncursionEndReason.Cleared, outcome.EndReason);
            Assert.AreEqual(2, outcome.ChambersCleared);
            Assert.IsTrue(outcome.Chambers.All(c => c.Cleared && c.Fuel == 70 && c.CounterFuel == 20));
            Assert.AreEqual(180, outcome.QuartzUsed);
            Assert.AreEqual(320, outcome.QuartzLeft);
            Assert.AreEqual(10 - 2 * perChamber, outcome.AttackersLeft.Single().Quantity);
        }

        [TestMethod]
        public void Defenders_ReplaceTheExtraQuartz()
        {
            var outcome = Resolve(Chambers((OreType.Ruby, 20)), 70, [Stack(OreType.Ruby, ItemStage.Faceted, 10)], [Stack(OreType.Ruby, ItemStage.Polished, 3)]);

            Assert.AreEqual(1, outcome.ChambersCleared, "70 quartzos bastam quando a defesa absorve tudo");
            Assert.AreEqual(0, outcome.Chambers[0].CounterFuel);
            Assert.AreEqual(1, outcome.Chambers[0].DefendersUsed.Single().Quantity);
            Assert.AreEqual(2, outcome.DefendersLeft.Single().Quantity);
        }

        [TestMethod]
        public void OutOfFuel_CountsTheCounterAttack_AndSpendsNothingInThatChamber()
        {
            var attackers = new[] { Stack(OreType.Ruby, ItemStage.Faceted, 10) };

            var exact = Resolve(Chambers((OreType.Ruby, 20)), 90, attackers);
            Assert.AreEqual(1, exact.ChambersCleared);
            Assert.AreEqual(0, exact.QuartzLeft);

            var outcome = Resolve(Chambers((OreType.Ruby, 20), (OreType.Ruby, 20)), 90 + 89, attackers);
            Assert.AreEqual(IncursionEndReason.OutOfFuel, outcome.EndReason);
            Assert.AreEqual(1, outcome.ChambersCleared);
            Assert.AreEqual(89, outcome.QuartzLeft);
            Assert.AreEqual(0, outcome.Chambers[1].Fuel);
            Assert.AreEqual(0, outcome.Chambers[1].AttackersUsed.Count);
            Assert.AreEqual(10 - UnitsFor(OreType.Ruby, OreType.Ruby, 20), outcome.AttackersLeft.Single().Quantity);
        }

        [TestMethod]
        public void OutOfAttack_StopsThere_AndKeepsTheGems()
        {
            var outcome = Resolve(Chambers((OreType.Ruby, 500), (OreType.Ruby, 1)), 9999, [Stack(OreType.Ruby, ItemStage.Faceted, 2)]);

            Assert.AreEqual(IncursionEndReason.OutOfAttack, outcome.EndReason);
            Assert.AreEqual(0, outcome.ChambersCleared, "a segunda câmara não é tentada");
            Assert.AreEqual(2, outcome.Chambers.Count);
            Assert.AreEqual(9999, outcome.QuartzLeft);
            Assert.AreEqual(2, outcome.AttackersLeft.Single().Quantity);
        }

        [TestMethod]
        public void EachChamber_UsesTheBestElementFirst_WhateverTheListOrder()
        {
            OreType[] gems = [OreType.Ruby, OreType.Sapphire, OreType.Emerald];
            double Mult(OreType a, OreType d) => Rules.ElementMultiplier(Rules.ElementOf(a), Rules.ElementOf(d));

            // uma câmara contra a qual uma gema tem vantagem e outra não
            var pair = (from t in Rules.IncursionOres(3).Select(o => o.Ore)
                        from good in gems
                        from bad in gems
                        where Mult(good, t) > Mult(bad, t)
                        select (Target: t, Good: good, Bad: bad)).First();

            foreach (var order in new[] { new[] { pair.Good, pair.Bad }, [pair.Bad, pair.Good] })
            {
                var outcome = Resolve(Chambers((pair.Target, 5)), 9999, order.Select(o => Stack(o, ItemStage.Faceted, 5)).ToArray());
                Assert.AreEqual(pair.Good, outcome.Chambers[0].AttackersUsed.Single().Ore);
            }

            var weak = (from t in Rules.IncursionOres(3).Select(o => o.Ore)
                        from good in gems
                        from bad in gems
                        where Mult(t, good) < Mult(t, bad)
                        select (Target: t, Good: good, Bad: bad)).First();

            var defended = Resolve(Chambers((weak.Target, 5)), 9999, [Stack(weak.Good, ItemStage.Faceted, 50)],
                [Stack(weak.Bad, ItemStage.Polished, 5), Stack(weak.Good, ItemStage.Polished, 5)]);
            Assert.AreEqual(weak.Good, defended.Chambers[0].DefendersUsed.Single().Ore);
        }

        [TestMethod]
        public void EqualMultipliers_FollowTheListOrder()
        {
            var first = Resolve(Chambers((OreType.Ruby, 5)), 9999, [Stack(OreType.Ruby, ItemStage.Polished, 9), Stack(OreType.Ruby, ItemStage.Faceted, 9)]);
            var second = Resolve(Chambers((OreType.Ruby, 5)), 9999, [Stack(OreType.Ruby, ItemStage.Faceted, 9), Stack(OreType.Ruby, ItemStage.Polished, 9)]);

            Assert.AreEqual(ItemStage.Polished, first.Chambers[0].AttackersUsed[0].Stage);
            Assert.AreEqual(ItemStage.Faceted, second.Chambers[0].AttackersUsed[0].Stage);
        }

        [TestMethod]
        public void GemAttackSkill_Applies()
        {
            int units = UnitsFor(OreType.Ruby, OreType.Ruby, 200);
            GemStack[] oneShort = [Stack(OreType.Ruby, ItemStage.Faceted, units - 1)];

            Assert.AreEqual(0, Resolve(Chambers((OreType.Ruby, 200)), 9999, oneShort).ChambersCleared);
            Assert.AreEqual(1, Resolve(Chambers((OreType.Ruby, 200)), 9999, oneShort, gemAttack: Balance.GemAttack.MaxLevel).ChambersCleared);
        }
    }

    [TestClass]
    public class IncursionAdvisorTests : GameRulesTestBase
    {
        private static readonly DateOnly Week = new(2026, 10, 3);

        private static readonly OreType[] MineGems = [OreType.Ruby, OreType.Sapphire, OreType.Emerald];

        private static List<GemStack> Stock(int quantity, params OreType[] ores) =>
            ores.SelectMany(o => new[] { new GemStack(o, ItemStage.Polished, quantity), new GemStack(o, ItemStage.Faceted, quantity) }).ToList();

        private (IncursionLoad Load, IncursionOutcome Outcome) Suggest(IncursionRouteOptions route, List<IncursionChamberDTO> chambers, int quartz, List<GemStack> gems, int capacity, int gemAttack = 0)
        {
            var load = IncursionAdvisor.Suggest(Rules, route, chambers, quartz, gems, capacity, gemAttack);
            return (load, IncursionCombat.Resolve(Rules, route, chambers, load.Quartz, load.Attackers, load.Defenders, gemAttack));
        }

        [TestMethod]
        public void AlwaysFitsTheStock_AndNothingIsLeftOver()
        {
            var random = new Random(42);
            OreType[] ores = Rules.IncursionOres(3).Select(o => o.Ore).ToArray();
            int cleared = 0, empty = 0;

            for (int i = 0; i < 150; i++)
            {
                var route = Rules.FindRoute(1 + i % 3)!;
                var chambers = IncursionTracker.RollChambers(Rules, i, Week, route, new HashSet<OreType>());
                int quartz = random.Next(0, 3000);
                int capacity = Rules.GolemCapacityFor(random.Next(0, 4));
                int gemAttack = random.Next(0, 11);
                var gems = Stock(1, ores).Select(g => g with { Quantity = random.Next(0, 9) }).Where(g => g.Quantity > 0).ToList();

                var (load, outcome) = Suggest(route, chambers, quartz, gems, capacity, gemAttack);

                Assert.IsTrue(load.Quartz <= quartz);
                Assert.IsTrue(load.Attackers.Concat(load.Defenders).Sum(g => g.Quantity) <= capacity);
                Assert.IsTrue(load.Attackers.Count <= Balance.Incursions.MaxStacks && load.Defenders.Count <= Balance.Incursions.MaxStacks);
                foreach (var g in load.Attackers.Concat(load.Defenders).GroupBy(g => (g.Ore, g.Stage)))
                    Assert.IsTrue(g.Sum(x => x.Quantity) <= gems.Single(s => (s.Ore, s.Stage) == g.Key).Quantity);

                if (load.Attackers.Count == 0) { empty++; Assert.AreEqual(0, load.Quartz); Assert.AreEqual(0, load.Defenders.Count); continue; }

                Assert.IsTrue(outcome.ChambersCleared > 0, "sempre aceita pelo send");
                Assert.AreEqual(0, outcome.QuartzLeft, $"caso {i}");
                Assert.AreEqual(0, outcome.AttackersLeft.Count + outcome.DefendersLeft.Count);
                if (outcome.EndReason == IncursionEndReason.Cleared) cleared++;
            }

            Assert.IsTrue(cleared > 30 && empty > 3, $"a amostra cobre os dois casos: {cleared} limpas, {empty} vazias");
        }

        [TestMethod]
        public void WithPlentyOfMineGems_ClearsEveryRoute_AtTheCapacityWhereItOpens()
        {
            foreach (var route in Balance.Incursions.Routes)
            {
                int capacity = Rules.GolemCapacityFor(route.Route - 1);
                for (int player = 1; player <= 60; player++)
                {
                    var chambers = IncursionTracker.RollChambers(Rules, player, Week, route, new HashSet<OreType>());
                    var (_, outcome) = Suggest(route, chambers, 100_000, Stock(100, MineGems), capacity);
                    Assert.AreEqual(IncursionEndReason.Cleared, outcome.EndReason, $"rota {route.Route}, jogador {player}");
                }
            }
        }

        /// <summary>A média do mínimo por rota e capacidade saiu de Tools/simulate_incursions.py; a heurística pode passar até 15% dela.</summary>
        [TestMethod]
        [DataRow(1, 20, 664)]
        [DataRow(2, 20, 2274)]
        [DataRow(2, 30, 1596)]
        [DataRow(3, 20, 5128)]
        [DataRow(3, 30, 4352)]
        [DataRow(3, 40, 3638)]
        [DataRow(3, 50, 3002)]
        public void Cost_StaysCloseToTheMinimumOfTheSimulation(int routeNumber, int capacity, double minimum)
        {
            var route = Rules.FindRoute(routeNumber)!;
            double average = Enumerable.Range(1, 60).Average(player =>
            {
                var load = Suggest(route, IncursionTracker.RollChambers(Rules, player, Week, route, new HashSet<OreType>()), 100_000, Stock(100, MineGems), capacity).Load;
                return load.Quartz + load.Attackers.Concat(load.Defenders).Sum(g => g.Quantity * (g.Stage == ItemStage.Faceted ? 700.0 : 25.0));
            });

            Assert.IsTrue(average <= minimum * 1.15, $"média {average:F0}, mínimo {minimum}");
        }

        [TestMethod]
        public void SparesTheRareGems_OnATie()
        {
            var route = Rules.FindRoute(1)!;
            for (int player = 1; player <= 30; player++)
            {
                var chambers = IncursionTracker.RollChambers(Rules, player, Week, route, new HashSet<OreType>());
                var mine = Suggest(route, chambers, 100_000, Stock(100, MineGems), 20).Load;
                var both = Suggest(route, chambers, 100_000, Stock(100, [OreType.Amethyst, .. MineGems]), 20).Load;

                double Cost(IncursionLoad l) => l.Quartz + l.Attackers.Concat(l.Defenders).Sum(g => g.Quantity * (g.Stage == ItemStage.Faceted ? 700 : 25));
                if (Cost(mine) <= Cost(both)) Assert.IsFalse(both.Attackers.Concat(both.Defenders).Any(g => g.Ore == OreType.Amethyst), $"jogador {player}");
            }
        }

        [TestMethod]
        public void LittleQuartz_UsesDefendersToGetThrough()
        {
            // o quartzo só cobre o custo fixo: sem defesa, o contra-ataque impediria a primeira câmara
            var route = Rules.FindRoute(3)!;
            List<IncursionChamberDTO> chambers = [new() { Number = 1, Ore = OreType.Ruby, Defense = 25, Reward = 1 }];

            var (load, outcome) = Suggest(route, chambers, route.FuelPerChamber, Stock(20, MineGems), 20);

            Assert.IsTrue(load.Defenders.Count > 0);
            Assert.AreEqual(1, outcome.ChambersCleared);
        }

        [TestMethod]
        public void NothingToSend_IsEmpty()
        {
            var route = Rules.FindRoute(1)!;
            var chambers = IncursionTracker.RollChambers(Rules, 1, Week, route, new HashSet<OreType>());

            Assert.AreEqual(IncursionLoad.Empty, Suggest(route, chambers, 5000, [], 20).Load);
            Assert.AreEqual(IncursionLoad.Empty, Suggest(route, chambers, route.FuelPerChamber - 1, Stock(50, MineGems), 20).Load);
        }
    }

    [TestClass]
    public class IncursionServiceTests : ShardsServiceTestBase
    {
        private IncursionService Incursions => new(Db, Rules, new ShardsMapper(Rules));

        private async Task SetSkillAsync(SkillType type, int level, int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = type, Level = level });
            await ctx.SaveChangesAsync();
        }

        private async Task GiveAsync(OreType ore, ItemStage stage, int quantity, int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = player.Id, OreType = ore, Stage = stage, Quantity = quantity });
            await ctx.SaveChangesAsync();
        }

        private async Task<IncursionsStateRes> SeedAsync(int level = 1, int uid = 7)
        {
            await SeedPlayerAsync(uid);
            await SetSkillAsync(SkillType.Incursions, level, uid);
            return (await Players.GetStateAsync(uid)).Incursions!;
        }

        private static SendIncursionReq Req(int quartz, GemStackReq[] attackers, GemStackReq[]? defenders = null, bool preview = true) =>
            new() { Quartz = quartz, Attackers = [.. attackers], Defenders = defenders is null ? null : [.. defenders], Preview = preview };

        private static GemStackReq Gem(string ore, string stage, int quantity) => new() { Ore = ore, Stage = stage, Quantity = quantity };

        private static async Task<ShardsErrorCode> CodeOf(Func<Task> action) => (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code;

        [TestMethod]
        public async Task State_IsNullWithoutTheSkill_AndCreatesNothing()
        {
            await SeedPlayerAsync();

            var state = await Players.GetStateAsync(7);

            Assert.IsNull(state.Incursions);
            Assert.IsNull(state.Ores.Single(o => o.OreType == OreType.Quartz).IncursionRoute);
            Assert.AreEqual(3, state.Ores.Single(o => o.OreType == OreType.Amethyst).IncursionRoute);
            await using var ctx = Db.CreateDbContext();
            Assert.AreEqual(0, await ctx.Incursion.CountAsync());
        }

        [TestMethod]
        public async Task State_CreatesTheThreeRoutesOnce_WithTheLockedOnesVisible()
        {
            var first = await SeedAsync(level: 1);
            var second = (await Players.GetStateAsync(7)).Incursions!;

            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, first.Items.Select(i => i.Route).ToArray());
            CollectionAssert.AreEqual(new[] { true, false, false }, first.Items.Select(i => i.SkillAllows).ToArray());
            CollectionAssert.AreEqual(new[] { true, false, false }, first.Items.Select(i => i.CanSend).ToArray());
            CollectionAssert.AreEqual(new[] { 3, 4, 5 }, first.Items.Select(i => i.Chambers.Count).ToArray());
            Assert.AreEqual(20, first.Capacity);
            Assert.AreEqual(20, first.QuartzPerCounterPoint);
            Assert.AreEqual(Rules.NextWeekResetUtc, first.ResetsAtUtc);
            Assert.AreEqual(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second), "a segunda leitura não sorteia de novo");
        }

        [TestMethod]
        public async Task NewWeek_BringsNewRoutes_AndTheOldOnesExpire()
        {
            var old = await SeedAsync();
            await SetSkillAsync(SkillType.GolemCapacity, 2);
            Time.Advance(TimeSpan.FromDays(7));

            var fresh = (await Players.GetStateAsync(7)).Incursions!;

            Assert.AreEqual(3, fresh.Items.Count);
            Assert.IsFalse(fresh.Items.Select(i => i.Id).Intersect(old.Items.Select(i => i.Id)).Any());
            Assert.AreEqual(40, fresh.Capacity);
            Assert.AreEqual(ShardsErrorCode.IncursionExpired, await CodeOf(() => Incursions.SuggestAsync(7, old.Items[0].Id)));
        }

        [TestMethod]
        public async Task SuggestThenPreview_IsAccepted_AndWritesNothing()
        {
            var state = await SeedAsync();
            int id = state.Items[0].Id;
            await GiveOresAsync(OreType.Quartz, 5000);
            foreach (var ore in new[] { OreType.Ruby, OreType.Sapphire, OreType.Emerald }) await GiveAsync(ore, ItemStage.Polished, 40);

            var load = await Incursions.SuggestAsync(7, id);
            GemStackReq[] ToReq(List<GemStackRes> gems) => gems.Select(g => Gem(g.OreType.ToString(), g.Stage.ToString(), g.Quantity)).ToArray();
            string before = JsonSerializer.Serialize(await Players.GetStateAsync(7));
            var res = await Incursions.SendAsync(7, id, Req(load.Quartz, ToReq(load.Attackers), ToReq(load.Defenders)));

            Assert.IsTrue(res.Preview);
            Assert.IsTrue(res.CanConfirm);
            Assert.IsNull(res.Blocker);
            Assert.AreEqual(3, res.ChambersCleared);
            Assert.AreEqual(IncursionEndReason.Cleared, res.EndReason);
            Assert.AreEqual(Start.AddHours(23), res.EndsAtUtc);
            Assert.AreEqual(15, res.XpGained);
            Assert.AreEqual(0, res.Leftovers.Quartz);
            Assert.AreEqual(0, res.Leftovers.Gems.Count);
            CollectionAssert.AreEqual(state.Items[0].Chambers.Select(c => c.Reward).ToArray(), res.Chambers.Select(c => c.Reward.Quantity).ToArray());
            Assert.AreEqual(before, JsonSerializer.Serialize(await Players.GetStateAsync(7)), "a prévia não grava");
        }

        [TestMethod]
        public async Task Preview_ReportsTheBlocker()
        {
            int id = (await SeedAsync()).Items[0].Id;
            await GiveOresAsync(OreType.Quartz, 1000);
            await GiveAsync(OreType.Ruby, ItemStage.Faceted, 20);

            async Task<string?> BlockerAsync(SendIncursionReq? req) => (await Incursions.SendAsync(7, id, req)).Blocker;

            Assert.AreEqual("GolemOverloaded", await BlockerAsync(Req(1000, [Gem("Ruby", "Faceted", 21)])));
            Assert.IsNull(await BlockerAsync(Req(1000, [Gem("Ruby", "Faceted", 20)])), "a capacidade exata cabe");
            Assert.AreEqual("NotEnoughResources", await BlockerAsync(Req(1001, [Gem("Ruby", "Faceted", 20)])));
            Assert.AreEqual("NotEnoughResources", await BlockerAsync(Req(1000, [Gem("Sapphire", "Faceted", 1)])));
            Assert.AreEqual("InvalidSupplies", await BlockerAsync(Req(10, [Gem("Ruby", "Faceted", 20)])));
            Assert.AreEqual("InvalidSupplies", await BlockerAsync(Req(0, [])));
            Assert.AreEqual("GolemOverloaded", await BlockerAsync(Req(0, [Gem("Ruby", "Faceted", int.MaxValue)], [Gem("Ruby", "Faceted", int.MaxValue)])), "sem estouro de inteiro");
        }

        [TestMethod]
        public async Task Preview_SumsTheSameGemInBothLists()
        {
            int id = (await SeedAsync()).Items[0].Id;
            await GiveOresAsync(OreType.Quartz, 1000);
            await GiveAsync(OreType.Ruby, ItemStage.Faceted, 15);

            var res = await Incursions.SendAsync(7, id, Req(1000, [Gem("Ruby", "Faceted", 10)], [Gem("Ruby", "Faceted", 10)]));

            Assert.AreEqual("NotEnoughResources", res.Blocker);
            Assert.AreEqual(20, res.Load);
        }

        [TestMethod]
        public async Task InvalidBodies_AreRejected()
        {
            int id = (await SeedAsync()).Items[0].Id;
            Task<ShardsErrorCode> Send(SendIncursionReq? req) => CodeOf(() => Incursions.SendAsync(7, id, req));

            Assert.AreEqual(ShardsErrorCode.InvalidSupplies, await Send(Req(-1, [])));
            Assert.AreEqual(ShardsErrorCode.InvalidSupplies, await Send(Req(1, [Gem("Ruby", "Faceted", 0)])));
            Assert.AreEqual(ShardsErrorCode.InvalidGem, await Send(Req(1, [Gem("Quartz", "Faceted", 1)])));
            Assert.AreEqual(ShardsErrorCode.InvalidStage, await Send(Req(1, [Gem("Ruby", "Raw", 1)])));
            Assert.AreEqual(ShardsErrorCode.InvalidSupplies, await Send(null));
        }

        [TestMethod]
        public async Task LockedMissingAndOthersRoutes_AreRejected()
        {
            var mine = await SeedAsync(level: 1);
            var other = await SeedAsync(level: 3, uid: 8);

            Assert.AreEqual(ShardsErrorCode.IncursionLocked, await CodeOf(() => Incursions.SuggestAsync(7, mine.Items[1].Id)));
            Assert.AreEqual(ShardsErrorCode.IncursionLocked, await CodeOf(() => Incursions.SendAsync(7, mine.Items[2].Id, Req(1, []))));
            Assert.AreEqual(ShardsErrorCode.IncursionNotFound, await CodeOf(() => Incursions.SuggestAsync(7, other.Items[0].Id)));
            Assert.AreEqual(ShardsErrorCode.IncursionNotFound, await CodeOf(() => Incursions.SendAsync(7, 99999, Req(1, []))));
        }

        [TestMethod]
        public async Task Suggest_WithoutGems_IsEmpty()
        {
            int id = (await SeedAsync()).Items[0].Id;
            await GiveOresAsync(OreType.Quartz, 5000);

            var load = await Incursions.SuggestAsync(7, id);

            Assert.AreEqual(0, load.Quartz + load.Attackers.Count + load.Defenders.Count);
        }

        [TestMethod]
        public async Task Skills_AreUnlockedInOrder()
        {
            await SeedPlayerAsync();
            await using (var ctx = Db.CreateDbContext())
            {
                var player = await ctx.Player.SingleAsync(p => p.UserId == 7);
                player.Level = 24;
                player.SkillPoints = 3;
                await ctx.SaveChangesAsync();
            }

            Assert.AreEqual(ShardsErrorCode.SkillLocked, await CodeOf(() => Skills.DistributeAsync(7, "Incursions")), "falta Depósitos");
            await SetSkillAsync(SkillType.Deposits, 1);
            Assert.AreEqual(ShardsErrorCode.SkillLocked, await CodeOf(() => Skills.DistributeAsync(7, "GolemCapacity")), "falta Incursões");

            await Skills.DistributeAsync(7, "Incursions");
            var res = await Skills.DistributeAsync(7, "GolemCapacity");

            Assert.AreEqual(1, res.Skills.Single(s => s.Type == SkillType.GolemCapacity).Level);
            Assert.AreEqual(1, res.SkillPoints);
        }
    }
}
