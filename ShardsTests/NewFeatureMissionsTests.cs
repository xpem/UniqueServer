using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Rules;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>Missões das funcionalidades novas: nome da mina, skills de energia e de ataque, esgotar depósito, vagonete 6 e a diária Explore.</summary>
    [TestClass]
    public class NewFeatureMissionsTests : ShardsServiceTestBase
    {
        private DepositService Deposits => new(Db, Rules, new ShardsMapper(Rules));

        private async Task ChangeAsync(Func<Shards.Repo.ShardsDbctx, PlayerDTO, Task> change)
        {
            await using var ctx = Db.CreateDbContext();
            await change(ctx, await ctx.Player.SingleAsync());
            await ctx.SaveChangesAsync();
        }

        private Task SetSkillAsync(SkillType type, int level) => ChangeAsync(async (ctx, player) =>
        {
            var skill = await ctx.PlayerSkill.FirstOrDefaultAsync(s => s.PlayerId == player.Id && s.SkillType == type);
            if (skill is null) ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = type, Level = level });
            else skill.Level = level;
        });

        /// <summary>Depósito de ametista (1 unidade por ponto) aberto e com a defesa em zero.</summary>
        private async Task<int> SeedBrokenDepositAsync(int stock)
        {
            await SetSkillAsync(SkillType.Deposits, 3);
            int id = (await Players.GetStateAsync(7)).Deposits!.Items.First().Id;
            await ChangeAsync(async (ctx, _) =>
            {
                var d = await ctx.Deposit.SingleAsync(x => x.Id == id);
                d.Status = DepositStatus.Open;
                d.Ore = OreType.Amethyst;
                d.Element = Element.Crown;
                d.DefenseCurrent = 0;
                d.DefenseRegenFromUtc = Rules.UtcNow;
                d.StockMax = d.StockRemaining = stock;
            });
            return id;
        }

        private async Task<MissionStatus?> StatusInStateAsync(MissionType type)
        {
            await Players.GetStateAsync(7);
            await using var ctx = Db.CreateDbContext();
            return (await ctx.PlayerMission.AsNoTracking().SingleOrDefaultAsync(m => m.MissionType == type))?.Status;
        }

        [TestMethod]
        public async Task NameMine_CompletesOnRename_AndSurvivesErasingTheName()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.NameMine);

            Assert.AreEqual(0, (await Mines.RenameAsync(7, 1, "  ")).Missions.Count, "nome vazio não conta");

            var res = await Mines.RenameAsync(7, 1, "Toca");
            Assert.AreEqual(MissionType.NameMine, res.Missions.Single().Type);
            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single().Status);

            Assert.AreEqual(0, (await Mines.RenameAsync(7, 1, null)).Missions.Count);
            Assert.AreEqual(MissionStatus.Completed, await StatusInStateAsync(MissionType.NameMine));
        }

        [TestMethod]
        [DataRow(MissionType.MaxEnergyTraining, SkillType.MaxEnergy)]
        [DataRow(MissionType.GemAttackTraining, SkillType.GemAttack)]
        [DataRow(MissionType.MaxExploreTraining, SkillType.MaxExploreEnergy)]
        public async Task SkillMissions_CompleteOnTheirOwnSkill(MissionType mission, SkillType skill)
        {
            await SeedPlayerAsync();
            await SeedChainAsync(mission);
            await SetSkillAsync(SkillType.Workshop, 1);
            await SetSkillAsync(SkillType.Deposits, 1);
            await ChangeAsync((_, player) => { player.Level = 20; player.SkillPoints = 2; return Task.CompletedTask; });

            Assert.AreEqual(0, (await Skills.DistributeAsync(7, "DoubleDrop")).Missions.Count);

            var changed = (await Skills.DistributeAsync(7, skill.ToString())).Missions.Single();
            Assert.AreEqual(mission, changed.Type);
            Assert.AreEqual(MissionStatus.Completed, changed.Status);
        }

        [TestMethod]
        public async Task DepositDepleted_CompletesOnlyWhenTheStockEnds()
        {
            await SeedPlayerAsync();
            int id = await SeedBrokenDepositAsync(stock: 15);
            await SeedChainAsync(MissionType.DepositDepleted);

            Assert.AreEqual(0, (await Deposits.MineAsync(7, id, 10)).Missions.Count);

            var res = await Deposits.MineAsync(7, id, 10);
            Assert.IsTrue(res.Depleted);
            Assert.AreEqual(MissionType.DepositDepleted, res.Missions.Single().Type);
            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single().Status);
        }

        [TestMethod]
        public async Task CartLevel2_CompletesOnTheUpgradeToLevel2_AndCanBeClaimedByName()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.CartLevel2);
            await SetSkillAsync(SkillType.CartCapacity, 2);
            await GiveOresAsync(OreType.Quartz, 1_100);

            Assert.AreEqual(0, (await Mines.UpgradeCartAsync(7, 1)).Missions.Count, "nível 1 ainda não");
            Assert.AreEqual(MissionType.CartLevel2, (await Mines.UpgradeCartAsync(7, 1)).Missions.Single().Type);

            var res = await Missions.ClaimAsync(7, "CartLevel2");
            Assert.AreEqual(200, res.Rewards.Ores.Single().Quantity);
            Assert.AreEqual(MissionType.FirstGem, res.Missions.Last().Type);
        }

        /// <summary>
        /// Quem estava no meio da cadeia antiga (Primeira Gema, Diversificação, Vagonete Reforçado, Dupla Sorte, Colecionador) quando a ordem
        /// mudou: pode ficar com mais de uma missão ativa, mas nenhuma se perde, repete ou trava, e a cadeia segue até a oficina.
        /// </summary>
        [TestMethod]
        [DataRow(0), DataRow(1), DataRow(2), DataRow(3), DataRow(4)]
        public async Task PlayersInTheMiddleOfTheOldOrder_FinishEveryMissionOnce(int oldPosition)
        {
            MissionType[] oldOrder = [MissionType.FirstGem, MissionType.Diversification, MissionType.CartLevel3, MissionType.DoubleLuck, MissionType.Collector];
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.NameMine, MissionStatus.Claimed);
            await ChangeAsync((ctx, player) =>
            {
                for (int i = 0; i <= oldPosition; i++)
                    ctx.PlayerMission.Add(new PlayerMissionDTO { PlayerId = player.Id, MissionType = oldOrder[i], Status = i < oldPosition ? MissionStatus.Claimed : MissionStatus.Active });
                return Task.CompletedTask;
            });

            // resgata tudo o que aparecer, até sobrar só a oficina
            var claimed = new List<MissionType>();
            for (int guard = 0; guard < 10; guard++)
            {
                var open = (await Players.GetStateAsync(7)).Missions.Select(m => m.Type).Where(t => t != MissionType.OpenWorkshop).ToList();
                if (open.Count == 0) break;

                await ChangeAsync(async (ctx, _) => (await ctx.PlayerMission.SingleAsync(m => m.MissionType == open[0])).Status = MissionStatus.Completed);
                await Missions.ClaimAsync(7, open[0].ToString());
                claimed.Add(open[0]);
            }

            CollectionAssert.AreEquivalent(oldOrder.Skip(oldPosition).Append(MissionType.CartLevel2).ToArray(), claimed);
            Assert.AreEqual(MissionType.OpenWorkshop, (await Players.GetStateAsync(7)).Missions.Single().Type);

            await using var after = Db.CreateDbContext();
            var rows = await after.PlayerMission.AsNoTracking().Select(m => m.MissionType).ToListAsync();
            Assert.AreEqual(rows.Distinct().Count(), rows.Count, "nenhuma missão repetida");
        }

        [TestMethod]
        public async Task CartLevel6_CompletesOnTheUpgradeToLevel6()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.CartLevel6);
            await SetSkillAsync(SkillType.CartCapacity, 6);
            await GiveOresAsync(OreType.Quartz, 100_000);
            await ChangeAsync(async (ctx, _) => (await ctx.Mine.SingleAsync()).CartLevel = 4);

            Assert.AreEqual(0, (await Mines.UpgradeCartAsync(7, 1)).Missions.Count, "nível 5 ainda não");
            Assert.AreEqual(MissionType.CartLevel6, (await Mines.UpgradeCartAsync(7, 1)).Missions.Single().Type);
        }

        [TestMethod]
        public async Task PlayersPastThosePoints_ReceiveTheNewMissions_AlreadyCompletedWhenSatisfied()
        {
            await SeedPlayerAsync();
            await Mines.RenameAsync(7, 1, "Toca");
            int id = await SeedBrokenDepositAsync(stock: 5);
            await Deposits.MineAsync(7, id, 5);
            await SeedChainAsync(MissionType.Extractor, MissionStatus.Claimed);

            // jogador antigo: a cadeia dele não tinha as missões do meio
            await ChangeAsync(async (ctx, _) => ctx.PlayerMission.RemoveRange(
                await ctx.PlayerMission.Where(m => m.MissionType == MissionType.NameMine || m.MissionType == MissionType.MaxEnergyTraining).ToListAsync()));

            Assert.AreEqual(MissionStatus.Completed, await StatusInStateAsync(MissionType.NameMine));
            Assert.AreEqual(MissionStatus.Active, await StatusInStateAsync(MissionType.MaxEnergyTraining));
            Assert.AreEqual(MissionStatus.Completed, await StatusInStateAsync(MissionType.DepositDepleted), "já tinha esgotado um depósito");
            Assert.IsNull(await StatusInStateAsync(MissionType.GemAttackTraining), "só depois de resgatar a anterior");
        }

        [TestMethod]
        public void Explore_IsOnlyDrawnWithAnExtractableDeposit()
        {
            DailyMissionType[] Draw(bool extractable) => DailyTracker
                .CreateMissingToday([], 5, new DateOnly(2026, 10, 10), 99, new DailyFacts(true, 2, extractable), Rules.UtcNow)
                .Select(m => m.DailyType).ToArray();

            CollectionAssert.DoesNotContain(Draw(false), DailyMissionType.Explore);
            CollectionAssert.Contains(Draw(true), DailyMissionType.Explore);
        }

        [TestMethod]
        [DataRow(20, 0, true)]
        [DataRow(19, 0, false, DisplayName = "estoque menor que a meta")]
        [DataRow(100, 25, false, DisplayName = "defesa já regenerou")]
        public async Task Explore_InTheState_FollowsTheDeposit(int stock, int hoursLater, bool expected)
        {
            Balance.Daily.MissionsPerDay = 99; // sem sorteio: entram todas as elegíveis
            await SeedPlayerAsync();
            await SeedBrokenDepositAsync(stock);
            await SeedChainAsync(MissionType.Specialization);
            Time.Now = Time.Now.AddHours(hoursLater);

            var daily = (await Players.GetStateAsync(7)).Daily!;

            Assert.AreEqual(expected, daily.Missions.Any(m => m.Type == DailyMissionType.Explore));
        }

        [TestMethod]
        public async Task Explore_CountsTheEnergyCharged_NotTheRequested()
        {
            await SeedPlayerAsync();
            int id = await SeedBrokenDepositAsync(stock: 12);
            await ChangeAsync((ctx, player) =>
            {
                ctx.DailyMission.Add(new DailyMissionDTO { PlayerId = player.Id, Day = Rules.DailyDay, DailyType = DailyMissionType.Explore });
                return Task.CompletedTask;
            });

            var changed = (await Deposits.MineAsync(7, id, 50)).DailyMissions.Single();

            Assert.AreEqual(DailyMissionType.Explore, changed.Type);
            Assert.AreEqual(12, changed.Progress);
            Assert.AreEqual(MissionStatus.Active, changed.Status);
        }
    }
}
