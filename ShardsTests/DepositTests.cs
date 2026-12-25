using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Service;

namespace ShardsTests
{
    [TestClass]
    public class DepositRulesTests : GameRulesTestBase
    {
        // 2026-10-03 é sábado; o reset das diárias (e da semana) é às 03:00 UTC. O relógio dos testes começa na terça 2026-10-06.
        private static readonly DateOnly Saturday = new(2026, 10, 3);

        private static DateTimeOffset At(int month, int day, int hour, int minute) => new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

        [TestMethod]
        public void GameWeek_TurnsOnSaturdayAtTheDailyResetHour()
        {
            Time.Now = At(10, 9, 12, 0);
            Assert.AreEqual(Saturday, Rules.GameWeek, "sexta");

            Time.Now = At(10, 10, 2, 59);
            Assert.AreEqual(Saturday, Rules.GameWeek, "sábado 02:59 UTC ainda é a sexta do jogo");

            Time.Now = At(10, 10, 3, 0);
            Assert.AreEqual(new DateOnly(2026, 10, 10), Rules.GameWeek, "sábado 03:00 UTC (meia-noite em Brasília)");

            Time.Now = At(10, 16, 12, 0);
            Assert.AreEqual(new DateOnly(2026, 10, 10), Rules.GameWeek, "a semana vai até a sexta seguinte");

            Time.Now = At(10, 17, 3, 0);
            Assert.AreEqual(new DateOnly(2026, 10, 17), Rules.GameWeek);
        }

        [TestMethod]
        public void NextWeekResetUtc_IsTheNextSaturdayAtResetHour()
        {
            Assert.AreEqual(new DateTime(2026, 10, 10, 3, 0, 0, DateTimeKind.Utc), Rules.NextWeekResetUtc);

            Time.Now = At(10, 10, 3, 0);
            Assert.AreEqual(new DateTime(2026, 10, 17, 3, 0, 0, DateTimeKind.Utc), Rules.NextWeekResetUtc);
        }

        [TestMethod]
        public void WeekStartDay_IsConfigurable()
        {
            Balance.Deposits.WeekStartDay = DayOfWeek.Monday;

            Assert.AreEqual(new DateOnly(2026, 10, 5), Rules.GameWeek, "terça 2026-10-06: a semana começou na segunda");
        }

        [TestMethod]
        public void RerollCost_FirstIsFree_ThenQuartzDoubling()
        {
            Assert.IsNull(Rules.RerollCost(0));

            Assert.AreEqual(500, Rules.RerollCost(1)!.Quantity);
            Assert.AreEqual(OreType.Quartz, Rules.RerollCost(1)!.Ore);
            Assert.AreEqual(1000, Rules.RerollCost(2)!.Quantity);
            Assert.AreEqual(2000, Rules.RerollCost(3)!.Quantity);
            Assert.AreEqual(4000, Rules.RerollCost(4)!.Quantity);
        }

        [TestMethod]
        public void RerollCost_DoesNotOverflow()
        {
            Assert.AreEqual(int.MaxValue, Rules.RerollCost(200)!.Quantity);
        }

        [TestMethod]
        public void EffectiveStatus_SealedFromPastWeekIsExpired_OpenPersists()
        {
            DepositDTO Make(DateOnly week, DepositStatus status) => new()
            {
                PlayerId = 1, Slot = 1, Ore = OreType.Ruby, WeekStart = week, Element = Element.Root, DefenseMax = 10, DefenseCurrent = 10,
                StockMax = 10, StockRemaining = 10, Status = status, CreatedAt = Start,
            };

            Assert.AreEqual(DepositStatus.Sealed, Rules.EffectiveStatus(Make(Saturday, DepositStatus.Sealed)));
            Assert.AreEqual(DepositStatus.Expired, Rules.EffectiveStatus(Make(Saturday.AddDays(-7), DepositStatus.Sealed)));
            Assert.AreEqual(DepositStatus.Open, Rules.EffectiveStatus(Make(Saturday.AddDays(-7), DepositStatus.Open)));
            Assert.AreEqual(DepositStatus.Depleted, Rules.EffectiveStatus(Make(Saturday.AddDays(-7), DepositStatus.Depleted)));
        }

        [TestMethod]
        public void AppSettings_Deposits_MatchTheDecisions()
        {
            Assert.AreEqual(DayOfWeek.Saturday, Balance.Deposits.WeekStartDay);
            Assert.AreEqual(3, Balance.Deposits.Slots);
            Assert.AreEqual(3, Balance.Deposits.MaxOpen);
            Assert.AreEqual(40, Balance.Deposits.PrizePerDefense, 1e-9);
            CollectionAssert.AreEqual(new[] { 50, 100, 200 }, Balance.Deposits.Tiers.OrderBy(t => t.Tier).Select(t => t.Defense).ToArray());
            CollectionAssert.AreEqual(new[] { 0.05, 0.1, 0.2 }, Balance.Deposits.Tiers.OrderBy(t => t.Tier).Select(t => t.CounterRatio).ToArray());
            Assert.AreEqual(72, Balance.Explore.MaxEnergy, "um dia cheio de regeneração (1 ponto a cada 20 min)");
            Assert.AreEqual(1200, Balance.Explore.SecondsPerPoint);
        }

        [TestMethod]
        public void StockFor_IsTheDefensePrizeDividedByTheOreValue()
        {
            Assert.AreEqual(667, Rules.StockFor(OreType.Ruby, 50), "50 x 40 / 3");
            Assert.AreEqual(1000, Rules.StockFor(OreType.Sapphire, 50), "50 x 40 / 2");
            Assert.AreEqual(667, Rules.StockFor(OreType.Emerald, 100), "100 x 40 / 6");
            Assert.AreEqual(667, Rules.StockFor(OreType.Amethyst, 200), "200 x 40 / 12");
            Assert.AreEqual(667, Rules.StockFor(OreType.Orpiment, 200), "200 x 40 / 12");
            Assert.AreEqual(1000, Rules.StockFor(OreType.Jasper, 50), "50 x 40 / 2");
            Assert.AreEqual(667, Rules.StockFor(OreType.Aragonite, 100), "100 x 40 / 6");
            Assert.ThrowsExactly<KeyNotFoundException>(() => Rules.StockFor(OreType.Quartz, 50));
        }

        [TestMethod]
        public void Roll_IsDeterministic_AndWithinTheRarityRange()
        {
            for (int player = 1; player <= 60; player++)
            {
                for (int slot = 1; slot <= 3; slot++)
                {
                    DepositRoll a = DepositTracker.Roll(Rules, player, Saturday, slot, 0, 3, null);
                    DepositRoll b = DepositTracker.Roll(Rules, player, Saturday, slot, 0, 3, null);

                    Assert.AreEqual(a, b, "mesma semente, mesma oferta");

                    DepositTierOptions tier = Rules.FindTier(Rules.DepositOf(a.Ore)!.Tier)!;
                    Assert.IsTrue(a.Defense >= Math.Floor(tier.Defense * (1 - tier.DefenseVariance)) && a.Defense <= Math.Ceiling(tier.Defense * (1 + tier.DefenseVariance)),
                        $"defesa {a.Defense} fora da faixa de {a.Ore}");
                    Assert.AreEqual(Rules.StockFor(a.Ore, a.Defense), a.Stock);
                    Assert.AreEqual(Rules.ElementOf(a.Ore), a.Element, "o elemento do depósito é o do minério");
                }
            }
        }

        [TestMethod]
        public void Roll_OnlyDrawsOresUpToTheUnlockedTier()
        {
            var level1 = Enumerable.Range(1, 300).Select(p => DepositTracker.Roll(Rules, p, Saturday, 1, 0, 1, null).Ore).ToHashSet();
            CollectionAssert.AreEquivalent(new[] { OreType.Ruby, OreType.Sapphire, OreType.Jasper }, level1.ToArray());

            var level2 = Enumerable.Range(1, 300).Select(p => DepositTracker.Roll(Rules, p, Saturday, 1, 0, 2, null).Ore).ToHashSet();
            CollectionAssert.AreEquivalent(new[] { OreType.Ruby, OreType.Sapphire, OreType.Jasper, OreType.Emerald, OreType.Aragonite }, level2.ToArray());

            var level3 = Enumerable.Range(1, 600).Select(p => DepositTracker.Roll(Rules, p, Saturday, 1, 0, 3, null).Ore).ToHashSet();
            CollectionAssert.AreEquivalent(new[] { OreType.Ruby, OreType.Sapphire, OreType.Emerald, OreType.Amethyst, OreType.Orpiment, OreType.Jasper, OreType.Aragonite }, level3.ToArray());
        }

        [TestMethod]
        public void Roll_FollowsTheWeights_RarerOresAppearLess()
        {
            var draws = Enumerable.Range(1, 5000).Select(p => DepositTracker.Roll(Rules, p, Saturday, 1, 0, 3, null).Ore).ToList();

            double Share(OreType ore) => draws.Count(o => o == ore) / (double)draws.Count;

            // pesos 4 (três comuns), 3 (duas médias) e 2 (duas raras), total 22: a ametista sai ~9% das vezes, a esmeralda ~14%
            Assert.IsTrue(Share(OreType.Amethyst) is > 0.06 and < 0.12, Share(OreType.Amethyst).ToString());
            Assert.IsTrue(Share(OreType.Emerald) is > 0.10 and < 0.18, Share(OreType.Emerald).ToString());
            Assert.IsTrue(Share(OreType.Amethyst) < Share(OreType.Emerald));
            Assert.IsTrue(Share(OreType.Orpiment) < Share(OreType.Aragonite) && Share(OreType.Aragonite) < Share(OreType.Jasper));
        }

        [TestMethod]
        public void Roll_WithExclude_NeverRepeatsTheCurrentOre()
        {
            for (int reroll = 1; reroll <= 100; reroll++)
            {
                OreType current = reroll % 2 == 0 ? OreType.Ruby : OreType.Sapphire;
                Assert.AreNotEqual(current, DepositTracker.Roll(Rules, 7, Saturday, 1, reroll, 3, current).Ore);
            }
        }

        [TestMethod]
        public void Roll_WithASingleOreAvailable_MayRepeatIt()
        {
            Balance.Ores.Single(o => o.Ore == OreType.Sapphire).Deposit = null;
            Balance.Ores.Single(o => o.Ore == OreType.Jasper).Deposit = null;

            Assert.AreEqual(OreType.Ruby, DepositTracker.Roll(Rules, 7, Saturday, 1, 1, 1, OreType.Ruby).Ore);
        }
    }

    [TestClass]
    public class DepositValidatorTests : GameRulesTestBase
    {
        private IEnumerable<string> Failures => new GameBalanceOptionsValidator().Validate(null, Balance).Failures ?? [];

        private OreDepositOptions DepositOf(OreType ore) => Balance.Ores.Single(o => o.Ore == ore).Deposit!;

        [TestMethod]
        public void RealAppSettings_AreValid()
        {
            Assert.IsTrue(new GameBalanceOptionsValidator().Validate(null, Balance).Succeeded);
        }

        [TestMethod]
        public void Explore_MustBePositive()
        {
            Balance.Explore.MaxEnergy = 0;
            Balance.Explore.SecondsPerPoint = 0;

            Assert.IsTrue(Failures.Any(f => f.Contains("Explore.MaxEnergy")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Explore.SecondsPerPoint")));
        }

        [TestMethod]
        public void Tiers_CannotBeEmpty_OrSkipLevels()
        {
            Balance.Deposits.Tiers[1].Tier = 5;

            Assert.IsTrue(Failures.Any(f => f.Contains("Deposits.Tiers") && f.Contains("sem repetir nem pular")));

            Balance.Deposits.Tiers.Clear();
            Assert.IsTrue(Failures.Any(f => f.Contains("Deposits.Tiers não pode ser vazio")));
        }

        [TestMethod]
        public void Tier_RejectsBadDefenseVarianceAndCounter()
        {
            Balance.Deposits.Tiers[0].Defense = 0;
            Balance.Deposits.Tiers[0].DefenseVariance = 1;
            Balance.Deposits.Tiers[1].CounterRatio = 0;
            Balance.Deposits.Tiers[2].CounterRatio = 6;

            Assert.IsTrue(Failures.Any(f => f.Contains("Tiers[1]") && f.Contains("Defense deve ser maior")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Tiers[1]") && f.Contains("DefenseVariance")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Tiers[2]") && f.Contains("CounterRatio")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Tiers[3]") && f.Contains("CounterRatio")));
        }

        [TestMethod]
        public void EveryTier_NeedsAtLeastOneOre()
        {
            DepositOf(OreType.Emerald).Tier = 1; // a faixa 2 fica sem minério

            DepositOf(OreType.Aragonite).Tier = 1;
            Assert.IsTrue(Failures.Any(f => f.Contains("Tiers[2]") && f.Contains("nenhum minério")));
        }

        [TestMethod]
        public void OreDeposit_RejectsBadValues()
        {
            DepositOf(OreType.Ruby).Weight = 0;
            DepositOf(OreType.Sapphire).Value = 0;
            DepositOf(OreType.Emerald).UnitsPerEnergy = 0;
            DepositOf(OreType.Amethyst).Tier = 9;

            Assert.IsTrue(Failures.Any(f => f.Contains("Ores[Ruby].Deposit") && f.Contains("Weight")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Ores[Sapphire].Deposit") && f.Contains("Value")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Ores[Emerald].Deposit") && f.Contains("UnitsPerEnergy")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Ores[Amethyst].Deposit") && f.Contains("faixa 9")));
        }

        [TestMethod]
        public void TheCurrency_CannotBeADepositPrize()
        {
            Balance.Ores.Single(o => o.Ore == OreType.Quartz).Deposit = new OreDepositOptions { Tier = 1, Weight = 1, Value = 1 };

            Assert.IsTrue(Failures.Any(f => f.Contains("laço de quartzo")));
        }

        [TestMethod]
        public void Reroll_RejectsBadValues()
        {
            Balance.Deposits.Reroll.FreePerWeek = -1;
            Balance.Deposits.Reroll.Cost.Quantity = 0;
            Balance.Deposits.Reroll.CostMultiplier = 0;

            Assert.IsTrue(Failures.Any(f => f.Contains("FreePerWeek")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Reroll.Cost.Quantity")));
            Assert.IsTrue(Failures.Any(f => f.Contains("CostMultiplier")));
        }

        [TestMethod]
        public void Reroll_MustBeChargedInTheCurrency()
        {
            Balance.Deposits.Reroll.Cost.Ore = OreType.Ruby;

            Assert.IsTrue(Failures.Any(f => f.Contains("Deposits.Reroll.Cost deve ser cobrado na moeda")));
        }

        [TestMethod]
        public void SlotsMaxOpenPrizeAndStacks_MustBePositive()
        {
            Balance.Deposits.Slots = 0;
            Balance.Deposits.MaxOpen = 0;
            Balance.Deposits.PrizePerDefense = 0;

            Assert.IsTrue(Failures.Any(f => f.Contains("Deposits.Slots")));
            Assert.IsTrue(Failures.Any(f => f.Contains("MaxOpen")));
            Assert.IsTrue(Failures.Any(f => f.Contains("PrizePerDefense")));
        }

        [TestMethod]
        public void SkillRequirements_RejectDuplicatesBeyondMaxAndSelfReference()
        {
            Balance.SkillRequirements.Add(new SkillRequirementOptions { Skill = SkillType.Workshop, Level = 1, MinPlayerLevel = 5 });
            Balance.SkillRequirements.Add(new SkillRequirementOptions { Skill = SkillType.Deposits, Level = 4, MinPlayerLevel = 30 });
            Balance.SkillRequirements.Add(new SkillRequirementOptions { Skill = SkillType.CartCapacity, Level = 1, MinPlayerLevel = 1, RequiresSkill = SkillType.CartCapacity, RequiresSkillLevel = 1 });
            Balance.SkillRequirements.Add(new SkillRequirementOptions { Skill = SkillType.DoubleDrop, Level = 1, MinPlayerLevel = 1, RequiresSkillLevel = 2 });
            Balance.SkillRequirements.Add(new SkillRequirementOptions { Skill = SkillType.MineSlots, Level = 1, MinPlayerLevel = -1 });

            Assert.IsTrue(Failures.Any(f => f.Contains("Workshop nível 1 está repetido")));
            Assert.IsTrue(Failures.Any(f => f.Contains("Deposits 4") && f.Contains("passa do máximo")));
            Assert.IsTrue(Failures.Any(f => f.Contains("CartCapacity 1") && f.Contains("ela mesma")));
            Assert.IsTrue(Failures.Any(f => f.Contains("DoubleDrop 1") && f.Contains("RequiresSkillLevel só vale")));
            Assert.IsTrue(Failures.Any(f => f.Contains("MineSlots 1") && f.Contains("MinPlayerLevel")));
        }
    }

    [TestClass]
    public class DepositStateTests : ShardsServiceTestBase
    {
        private DepositService Deposits => new(Db, Rules, new ShardsMapper(Rules));

        private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

        // os records trazem listas (comparação por referência): compara pelo JSON
        private static string Json(object value) => JsonSerializer.Serialize(value);

        /// <summary>Define o nível da skill Deposits direto no banco, sem gastar pontos.</summary>
        private async Task SetDepositsSkillAsync(int level, int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = SkillType.Deposits, Level = level });
            await ctx.SaveChangesAsync();
        }

        private async Task<int> RerollCountAsync(int depositId)
        {
            await using var ctx = Db.CreateDbContext();
            return (await ctx.Deposit.AsNoTracking().SingleAsync(d => d.Id == depositId)).RerollCount;
        }

        private async Task SetStatusAsync(int depositId, DepositStatus status)
        {
            await using var ctx = Db.CreateDbContext();
            var deposit = await ctx.Deposit.SingleAsync(d => d.Id == depositId);
            deposit.Status = status;
            await ctx.SaveChangesAsync();
        }

        private async Task<int> QuartzAsync(int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            return await ctx.InventoryItem.Where(i => i.PlayerId == player.Id && i.OreType == OreType.Quartz && i.Stage == ItemStage.Raw)
                .Select(i => i.Quantity).FirstOrDefaultAsync();
        }

        [TestMethod]
        public async Task State_WithoutTheDepositsSkill_HasNoDeposits_AndWritesNothing()
        {
            await SeedPlayerAsync();

            var state = await Players.GetStateAsync(7);

            Assert.IsNull(state.Deposits);
            await using var ctx = Db.CreateDbContext();
            Assert.AreEqual(0, await ctx.Deposit.CountAsync());
        }

        [TestMethod]
        public async Task State_WithTheSkill_CreatesThreeOffersOnFirstReadOfTheWeek()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);

            var state = await Players.GetStateAsync(7);

            var deposits = state.Deposits!;
            Assert.AreEqual("2026-10-03", deposits.WeekStart);
            Assert.AreEqual(new DateTime(2026, 10, 10, 3, 0, 0, DateTimeKind.Utc), deposits.ResetsAtUtc);
            Assert.AreEqual(0, deposits.OpenCount);
            Assert.AreEqual(3, deposits.MaxOpen);
            Assert.AreEqual(3, deposits.UnlockedTier);
            Assert.AreEqual(3, deposits.MaxTier);
            Assert.AreEqual(3, deposits.Items.Count);
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, deposits.Items.Select(i => i.Slot).ToArray());

            foreach (var item in deposits.Items)
            {
                var tier = Balance.Deposits.Tiers.Single(t => t.Tier == item.Rarity);
                Assert.AreEqual(tier.Name, item.Tier);
                Assert.AreEqual(Rules.ElementOf(item.OreType), item.Element);
                Assert.AreEqual(DepositStatus.Sealed, item.Status);
                Assert.IsTrue(item.CanRotate);
                Assert.AreEqual(deposits.ResetsAtUtc, item.ExpiresAtUtc);
                Assert.AreEqual(item.DefenseMax, item.DefenseCurrent);
                Assert.AreEqual(item.StockMax, item.StockRemaining);
                Assert.AreEqual(Rules.StockFor(item.OreType, item.DefenseMax), item.StockMax);
                Assert.IsTrue(item.DefenseMax >= tier.Defense * 0.8 - 1 && item.DefenseMax <= tier.Defense * 1.2 + 1, $"{item.OreType}: {item.DefenseMax}");
                Assert.AreEqual(Rules.DepositOf(item.OreType)!.UnitsPerEnergy, item.UnitsPerEnergy);
            }
        }

        [TestMethod]
        public async Task State_TheSkillLevelLimitsTheRarityOfTheOffers()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(1);

            var deposits = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(1, deposits.UnlockedTier);
            Assert.AreEqual(3, deposits.Items.Count);
            Assert.IsTrue(deposits.Items.All(i => i.Rarity == 1 && i.OreType is OreType.Ruby or OreType.Sapphire or OreType.Jasper));
        }

        [TestMethod]
        public async Task State_WithAnOpenDepositButNoSkill_StillShowsTheBlock()
        {
            await SeedPlayerAsync();
            int playerId;
            await using (var ctx = Db.CreateDbContext())
            {
                playerId = (await ctx.Player.SingleAsync(p => p.UserId == 7)).Id;
                ctx.Deposit.Add(new DepositDTO
                {
                    PlayerId = playerId, Slot = 1, Ore = OreType.Amethyst, WeekStart = new DateOnly(2026, 9, 26), Element = Element.Crown,
                    DefenseMax = 100, DefenseCurrent = 10, StockMax = 100, StockRemaining = 100, Status = DepositStatus.Open, CreatedAt = Start,
                });
                await ctx.SaveChangesAsync();
            }

            var deposits = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(0, deposits.UnlockedTier);
            Assert.AreEqual(1, deposits.Items.Count, "o aberto de antes continua visível e usável");
            Assert.AreEqual(1, deposits.OpenCount);
            await using var verify = Db.CreateDbContext();
            Assert.AreEqual(1, await verify.Deposit.CountAsync(), "sem a skill nenhuma oferta nova é criada");
        }

        [TestMethod]
        public async Task State_RepeatedReads_ReturnTheSameOffers_AndDoNotDuplicateRows()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);

            var first = (await Players.GetStateAsync(7)).Deposits!;
            var second = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(Json(first), Json(second));
            await using var ctx = Db.CreateDbContext();
            Assert.AreEqual(3, await ctx.Deposit.CountAsync());
        }

        [TestMethod]
        public async Task State_DifferentPlayers_CanGetDifferentOffers()
        {
            await SeedPlayerAsync(7);
            await SeedPlayerAsync(8);
            await SetDepositsSkillAsync(3, 7);
            await SetDepositsSkillAsync(3, 8);

            var a = (await Players.GetStateAsync(7)).Deposits!;
            var b = (await Players.GetStateAsync(8)).Deposits!;

            Assert.IsFalse(a.Items.Select(i => (i.OreType, i.DefenseMax)).SequenceEqual(b.Items.Select(i => (i.OreType, i.DefenseMax))));
        }

        [TestMethod]
        public async Task State_NewWeek_CreatesNewOffers_AndUntouchedOnesDisappear()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var week1 = (await Players.GetStateAsync(7)).Deposits!;

            Time.Advance(TimeSpan.FromDays(7));
            var week2 = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual("2026-10-10", week2.WeekStart);
            Assert.AreEqual(3, week2.Items.Count, "as intocadas da semana passada expiraram e não aparecem");
            CollectionAssert.AreNotEqual(week1.Items.Select(i => i.Id).ToArray(), week2.Items.Select(i => i.Id).ToArray());
            Assert.IsTrue(week2.Items.All(i => i.Status == DepositStatus.Sealed));

            await using var ctx = Db.CreateDbContext();
            Assert.AreEqual(6, await ctx.Deposit.CountAsync(), "o histórico fica gravado");
        }

        [TestMethod]
        public async Task State_TheOfferRenewsOnSaturday_NotOnMonday()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            Time.Now = new DateTimeOffset(2026, 10, 9, 12, 0, 0, TimeSpan.Zero); // sexta
            var friday = (await Players.GetStateAsync(7)).Deposits!;

            Time.Now = new DateTimeOffset(2026, 10, 10, 2, 59, 0, TimeSpan.Zero); // ainda sexta no jogo
            var stillFriday = (await Players.GetStateAsync(7)).Deposits!;

            Time.Now = new DateTimeOffset(2026, 10, 10, 3, 0, 0, TimeSpan.Zero); // virou sábado
            var saturday = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(Json(friday), Json(stillFriday));
            Assert.AreNotEqual(friday.Items[0].Id, saturday.Items[0].Id);
            Assert.AreEqual("2026-10-10", saturday.WeekStart);
        }

        [TestMethod]
        public async Task State_AttackedDeposit_PersistsIntoTheNextWeek_AndCountsAsOpen()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var week1 = (await Players.GetStateAsync(7)).Deposits!;
            int attackedId = week1.Items[1].Id;
            await SetStatusAsync(attackedId, DepositStatus.Open);

            Time.Advance(TimeSpan.FromDays(7));
            var week2 = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(4, week2.Items.Count, "3 novas da semana mais a atacada que persiste");
            Assert.AreEqual(1, week2.OpenCount);

            var old = week2.Items.Single(i => i.Id == attackedId);
            Assert.AreEqual(DepositStatus.Open, old.Status);
            Assert.IsFalse(old.CanRotate);
            Assert.IsNull(old.ExpiresAtUtc);
            Assert.AreEqual(attackedId, week2.Items.Last().Id, "as da semana corrente vêm primeiro");
        }

        [TestMethod]
        public async Task State_RerollsBlock_StartsFreeThenShowsTheNextCost()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(1);

            var rerolls = (await Players.GetStateAsync(7)).Deposits!.Rerolls;

            Assert.AreEqual(0, rerolls.Used);
            Assert.AreEqual(1, rerolls.FreeLeft);
            Assert.IsNull(rerolls.NextCost, "a primeira é grátis");
            Assert.IsTrue(rerolls.CanAfford);
        }

        [TestMethod]
        public async Task State_SerializesTheContractTheFrontExpects()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);

            var state = await Players.GetStateAsync(7);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(state, Web));

            var player = doc.RootElement.GetProperty("player");
            Assert.AreEqual(Balance.Explore.MaxEnergy, player.GetProperty("exploreEnergy").GetInt32());
            Assert.AreEqual(Balance.Explore.MaxEnergy, player.GetProperty("exploreMaxEnergy").GetInt32());
            Assert.AreEqual(1200, player.GetProperty("exploreSecondsPerEnergy").GetInt32());
            Assert.AreEqual(JsonValueKind.Null, player.GetProperty("nextExploreEnergyAtUtc").ValueKind);

            var deposits = doc.RootElement.GetProperty("deposits");
            Assert.AreEqual("2026-10-03", deposits.GetProperty("weekStart").GetString());
            Assert.AreEqual(3, deposits.GetProperty("maxOpen").GetInt32());
            Assert.AreEqual(3, deposits.GetProperty("unlockedTier").GetInt32());
            Assert.AreEqual(3, deposits.GetProperty("maxTier").GetInt32());
            Assert.AreEqual(JsonValueKind.Null, deposits.GetProperty("rerolls").GetProperty("nextCost").ValueKind);

            var item = deposits.GetProperty("items")[0];
            Assert.IsTrue(new[] { "Light", "Medium", "Hard" }.Contains(item.GetProperty("tier").GetString()));
            Assert.AreEqual("Sealed", item.GetProperty("status").GetString());
            Assert.IsTrue(new[] { "Ruby", "Sapphire", "Emerald", "Amethyst", "Orpiment", "Jasper", "Aragonite" }.Contains(item.GetProperty("oreType").GetString()));
            Assert.IsTrue(new[] { "Root", "Vision", "Heart", "Crown", "Flow", "Sun" }.Contains(item.GetProperty("element").GetString()));
            Assert.IsTrue(item.GetProperty("rarity").GetInt32() is >= 1 and <= 3);
            Assert.IsTrue(item.GetProperty("unitsPerEnergy").GetInt32() >= 1);
            Assert.IsTrue(item.GetProperty("canRotate").GetBoolean());

            var skills = doc.RootElement.GetProperty("skills");
            Assert.IsTrue(skills.EnumerateArray().Any(s => s.GetProperty("type").GetString() == "Deposits" && s.GetProperty("maxLevel").GetInt32() == 3));
        }

        [TestMethod]
        public async Task State_WithoutTheSkill_SerializesDepositsAsNull()
        {
            await SeedPlayerAsync();

            var state = await Players.GetStateAsync(7);
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(state, Web));

            Assert.AreEqual(JsonValueKind.Null, doc.RootElement.GetProperty("deposits").ValueKind);
        }

        [TestMethod]
        public async Task Rotate_FirstIsFree_ThenQuartzDoubling_AndTheOreChanges()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            await GiveOresAsync(OreType.Quartz, 1600);
            var light = (await Players.GetStateAsync(7)).Deposits!.Items[0];

            var first = await Deposits.RotateAsync(7, light.Id);

            Assert.IsNull(first.Spent, "troca grátis");
            Assert.AreEqual(light.Id, first.Deposit.Id, "a mesma linha é reescrita");
            Assert.AreEqual(1, first.Deposit.Slot);
            Assert.AreNotEqual(light.OreType, first.Deposit.OreType);
            Assert.AreEqual(Rules.ElementOf(first.Deposit.OreType), first.Deposit.Element);
            Assert.AreEqual(1, first.Deposits.Rerolls.Used);
            Assert.AreEqual(0, first.Deposits.Rerolls.FreeLeft);
            Assert.AreEqual(500, first.Deposits.Rerolls.NextCost!.Quantity);
            Assert.AreEqual(1600, await QuartzAsync());

            var second = await Deposits.RotateAsync(7, light.Id);
            Assert.AreEqual(500, second.Spent!.Quantity);
            Assert.AreEqual(OreType.Quartz, second.Spent.OreType);
            Assert.AreNotEqual(first.Deposit.OreType, second.Deposit.OreType);
            Assert.AreEqual(1100, await QuartzAsync());
            Assert.AreEqual(1000, second.Deposits.Rerolls.NextCost!.Quantity);
            Assert.AreEqual(1100, second.Inventory.Single(i => i.OreType == OreType.Quartz).Quantity);

            var third = await Deposits.RotateAsync(7, light.Id);
            Assert.AreEqual(1000, third.Spent!.Quantity);
            Assert.AreEqual(100, await QuartzAsync());
            Assert.AreEqual(3, await RerollCountAsync(light.Id));
        }

        [TestMethod]
        public async Task Rotate_NeverDrawsAboveTheUnlockedRarity()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(1);
            await GiveOresAsync(OreType.Quartz, 100000);
            var item = (await Players.GetStateAsync(7)).Deposits!.Items[0];

            for (int i = 0; i < 8; i++)
            {
                var res = await Deposits.RotateAsync(7, item.Id);
                Assert.AreEqual(1, res.Deposit.Rarity, "com a skill no nível 1 só aparecem minérios da faixa 1");
            }
        }

        [TestMethod]
        public async Task Rotate_LimitIsForTheWholeWeek_NotPerSlot()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            await GiveOresAsync(OreType.Quartz, 500);
            var offers = (await Players.GetStateAsync(7)).Deposits!.Items;

            var first = await Deposits.RotateAsync(7, offers[0].Id);
            var second = await Deposits.RotateAsync(7, offers[1].Id);

            Assert.IsNull(first.Spent);
            Assert.AreEqual(500, second.Spent!.Quantity, "o outro slot já paga: a grátis da semana foi usada");
            Assert.AreEqual(2, second.Deposits.Rerolls.Used);
        }

        [TestMethod]
        public async Task Rotate_Rewrites_DefenseAndStock_ByTheNewOre()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var item = (await Players.GetStateAsync(7)).Deposits!.Items[2];

            var res = await Deposits.RotateAsync(7, item.Id);

            var tier = Balance.Deposits.Tiers.Single(t => t.Tier == res.Deposit.Rarity);
            Assert.IsTrue(res.Deposit.DefenseMax >= tier.Defense * 0.8 - 1 && res.Deposit.DefenseMax <= tier.Defense * 1.2 + 1);
            Assert.AreEqual(res.Deposit.DefenseMax, res.Deposit.DefenseCurrent);
            Assert.AreEqual(Rules.StockFor(res.Deposit.OreType, res.Deposit.DefenseMax), res.Deposit.StockMax);
            Assert.AreEqual(res.Deposit.StockMax, res.Deposit.StockRemaining);
        }

        [TestMethod]
        public async Task Rotate_WithoutQuartz_Fails_AndChangesNothing()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            await GiveOresAsync(OreType.Quartz, 499);
            var offers = (await Players.GetStateAsync(7)).Deposits!.Items;

            await Deposits.RotateAsync(7, offers[0].Id); // a grátis

            var before = (await Players.GetStateAsync(7)).Deposits!.Items.Single(i => i.Id == offers[0].Id);
            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.RotateAsync(7, offers[0].Id));

            Assert.AreEqual(ShardsErrorCode.NotEnoughResources, ex.Code);
            Assert.AreEqual(1, await RerollCountAsync(offers[0].Id));
            Assert.AreEqual(499, await QuartzAsync());
            Assert.AreEqual(Json(before), Json((await Players.GetStateAsync(7)).Deposits!.Items.Single(i => i.Id == offers[0].Id)));
        }

        [TestMethod]
        public async Task Rotate_AlreadyAttacked_IsRefused()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var offers = (await Players.GetStateAsync(7)).Deposits!.Items;
            await SetStatusAsync(offers[0].Id, DepositStatus.Open);

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.RotateAsync(7, offers[0].Id));

            Assert.AreEqual(ShardsErrorCode.DepositNotRotatable, ex.Code);
            Assert.AreEqual(0, await RerollCountAsync(offers[0].Id));
        }

        [TestMethod]
        public async Task Rotate_FromPastWeekUntouched_IsExpired()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var offers = (await Players.GetStateAsync(7)).Deposits!.Items;

            Time.Advance(TimeSpan.FromDays(7));

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.RotateAsync(7, offers[0].Id));

            Assert.AreEqual(ShardsErrorCode.DepositExpired, ex.Code);
        }

        [TestMethod]
        public async Task Rotate_AnotherPlayersDeposit_IsNotFound()
        {
            await SeedPlayerAsync(7);
            await SeedPlayerAsync(8);
            await SetDepositsSkillAsync(3, 7);
            var offers = (await Players.GetStateAsync(7)).Deposits!.Items;

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.RotateAsync(8, offers[0].Id));

            Assert.AreEqual(ShardsErrorCode.DepositNotFound, ex.Code);
            Assert.AreEqual(0, await RerollCountAsync(offers[0].Id));
        }

        [TestMethod]
        public async Task Rotate_UnknownId_IsNotFound()
        {
            await SeedPlayerAsync();

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.RotateAsync(7, 9999));

            Assert.AreEqual(ShardsErrorCode.DepositNotFound, ex.Code);
        }

        [TestMethod]
        public async Task Rotate_NewWeek_ResetsTheFreeRotation()
        {
            await SeedPlayerAsync();
            await SetDepositsSkillAsync(3);
            var week1 = (await Players.GetStateAsync(7)).Deposits!.Items;
            await Deposits.RotateAsync(7, week1[0].Id);

            Time.Advance(TimeSpan.FromDays(7));
            var week2 = (await Players.GetStateAsync(7)).Deposits!;

            Assert.AreEqual(0, week2.Rerolls.Used);
            Assert.AreEqual(1, week2.Rerolls.FreeLeft);

            var res = await Deposits.RotateAsync(7, week2.Items[0].Id);
            Assert.IsNull(res.Spent, "a grátis voltou na semana nova");
        }
    }
}
