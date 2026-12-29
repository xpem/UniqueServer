using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>A taxa de exploração e a ampliação do veio (Veio Profundo). O jogador 7 visita; 8 é o dono.</summary>
    public partial class VeinTests
    {
        private async Task<VeinRes> OccupyPayingAsync(int uid, int ownerUid, int fee) =>
            (await Veins.OccupyAsync(uid, (await MineOfAsync(ownerUid)) with { FeePercent = fee })).Current;

        /// <summary>7 dentro da mina de 8, com a taxa dada e energia de sobra.</summary>
        private async Task SeedVisitAsync(int fee, OreType ore = OreType.Quartz)
        {
            await SeedAsync(7, 8);
            await SetProductionAsync(8, ore);
            await Mines.SetVeinFeeAsync(8, 1, fee);
            await OccupyPayingAsync(7, 8, fee);
        }

        private static int Sum(IEnumerable<OreAmountRes> ores) => ores.Sum(o => o.Quantity);

        /// <summary>8 com a skill e o quartzo para ampliar até o nível dado.</summary>
        private async Task AllowUpgradeAsync(int level, int quartz = 600)
        {
            await SetSkillAsync(8, SkillType.VeinCapacity, level);
            await GiveOresAsync(OreType.Quartz, quartz, 8);
        }

        // ---------------------------------------------------------------- taxa

        [TestMethod]
        [DataRow(1)]
        [DataRow(100)]
        public async Task Fee_TenPercentOfAHundred_IsTen_InAnyBatchSize(int calls)
        {
            await SeedVisitAsync(10);

            int toOwner = 0, kept = 0;
            for (int i = 0; i < calls; i++)
            {
                var res = await Veins.MineAsync(7, 100 / calls);
                toOwner += Sum(res.Fee);
                kept += Sum(res.Drops);
            }

            Assert.AreEqual((10, 90), (toOwner, kept));
            Assert.AreEqual(90, await InventoryOf(OreType.Quartz));
            Assert.AreEqual(10, Sum((await OwnVeinAsync(8)).Fee));
            Assert.AreEqual(0, (await VeinRow(8)).FeeProgress);
        }

        [TestMethod]
        public async Task Fee_ProgressSurvivesLeavingAndComingBack()
        {
            await SeedVisitAsync(10);
            Assert.IsEmpty((await Veins.MineAsync(7, 9)).Fee);

            await Veins.LeaveAsync(7);
            await OccupyPayingAsync(7, 8, 10);
            var tenth = await Veins.MineAsync(7, 1);

            Assert.AreEqual(1, tenth.Fee.Single().Quantity);
            Assert.IsEmpty(tenth.Drops);
            Assert.AreEqual(1, tenth.Mined);
        }

        [TestMethod]
        public async Task Fee_NeverTakesTheDoubleDropExtra()
        {
            await SeedVisitAsync(10);
            await SetSkillAsync(7, SkillType.DoubleDrop, 5);

            var res = await Veins.MineAsync(7, 100);

            Assert.AreEqual((100, 190, 10), (res.DoubleDrops, Sum(res.Drops), Sum(res.Fee)));
        }

        [TestMethod]
        [DataRow(OreType.Quartz, DailyMissionType.Quartz)]
        [DataRow(OreType.Ruby, DailyMissionType.Gems)]
        public async Task Fee_DoesNotChangeXpNorDailies(OreType ore, DailyMissionType daily)
        {
            Random.Value = 0.5;
            await SeedVisitAsync(10, ore);
            await SetDailyAsync(DailyMissionType.Energy, daily);
            await EditVeinAsync(8, v => v.FeeProgress = 90);

            var paid = await Veins.MineAsync(7, 5);
            await EditVeinAsync(8, v => v.OccupantFee = 0);
            var free = await Veins.MineAsync(7, 5);

            Assert.AreEqual((1, 0), (Sum(paid.Fee), Sum(free.Fee)));
            Assert.AreEqual(free.XpGained, paid.XpGained);
            foreach (var type in new[] { DailyMissionType.Energy, daily })
            {
                Assert.AreEqual(5, paid.DailyMissions.Single(m => m.Type == type).Progress, type.ToString());
                Assert.AreEqual(10, free.DailyMissions.Single(m => m.Type == type).Progress, type.ToString());
            }
        }

        [TestMethod]
        public async Task Fee_FirstRubyGoesToTheOwner_SoOnlyTheOwnerGetsTheCard()
        {
            Random.Value = 0.5;
            await SeedVisitAsync(10, OreType.Ruby);
            await SeedChainAsync(MissionType.Collector);
            await GiveOresAsync(OreType.Sapphire, 1);
            await GiveOresAsync(OreType.Emerald, 1);
            await SeedChainAsync(MissionType.Collector, uid: 8);
            await GiveOresAsync(OreType.Sapphire, 1, 8);
            await GiveOresAsync(OreType.Emerald, 1, 8);
            await EditVeinAsync(8, v => v.FeeProgress = 90);

            async Task<bool> HasCardAsync(int uid) =>
                (await Players.GetStateAsync(uid)).Collection.Single(c => c.OreType == OreType.Ruby).Stages.Single(s => s.Stage == ItemStage.Raw).Obtained;

            var res = await Veins.MineAsync(7, 1);
            Assert.AreEqual(OreType.Ruby, res.Fee.Single().OreType);
            Assert.IsEmpty(res.Drops);
            Assert.IsFalse(res.Inventory.Any(i => i.OreType == OreType.Ruby));
            Assert.IsFalse(res.Missions.Any(m => m.Type == MissionType.Collector));
            Assert.IsFalse(await HasCardAsync(7));
            Assert.IsFalse(await HasCardAsync(8), "só na coleta");

            var collected = await Mines.CollectCartAsync(8, 1);
            Assert.AreEqual(MissionStatus.Completed, collected.Missions.Single(m => m.Type == MissionType.Collector).Status);
            Assert.IsTrue(await HasCardAsync(8));
        }

        [TestMethod]
        public async Task Fee_ChangeOnlyReachesTheNextVisitor()
        {
            await SeedVisitAsync(10);
            Assert.AreEqual(0, (await Mines.SetVeinFeeAsync(8, 1, 0)).Mine.Vein.FeePercent);

            var res = await Veins.MineAsync(7, 10);
            Assert.AreEqual((1, 10), (Sum(res.Fee), res.Current!.FeePercent));
            Assert.AreEqual(10, (await OccupyPayingAsync(7, 8, 3)).FeePercent, "já está nela: nada muda, nem a taxa é conferida");
            Assert.AreEqual(10, (await Players.GetStateAsync(7)).CurrentVein!.FeePercent);

            await Veins.LeaveAsync(7);
            Assert.AreEqual(0, (await OccupyAsync(7, 8)).FeePercent);
        }

        [TestMethod]
        public async Task Occupy_WithAnotherFeeOnScreen_ThrowsVeinFeeChanged_AndStaysInTheOldMine()
        {
            await SeedAsync(7, 8, 9);
            var before = await OccupyAsync(7, 9);
            await Mines.SetVeinFeeAsync(8, 1, 5);

            await AssertErrorAsync(ShardsErrorCode.VeinFeeChanged, () => OccupyPayingAsync(7, 8, 4));
            await AssertErrorAsync(ShardsErrorCode.VeinFeeChanged, () => OccupyPayingAsync(7, 8, 6));
            await AssertErrorAsync(ShardsErrorCode.VeinFeeChanged, () => OccupyAsync(7, 8)); // sem o campo, só entra em mina de 0%
            Assert.AreEqual(before, (await Veins.GetAsync(7, null)).Current);
            Assert.IsNull((await VeinRow(8)).OccupantId);

            Assert.AreEqual(5, (await OccupyPayingAsync(7, 8, 5)).FeePercent);
        }

        [TestMethod]
        public async Task SetFee_OutsideTheLimitOrMissing_ThrowsInvalidVeinFee()
        {
            await SeedAsync(8);
            foreach (int? fee in new int?[] { -1, 11, null })
                await AssertErrorAsync(ShardsErrorCode.InvalidVeinFee, () => Mines.SetVeinFeeAsync(8, 1, fee));
            await AssertErrorAsync(ShardsErrorCode.MineNotFound, () => Mines.SetVeinFeeAsync(8, 2, 5));

            Assert.AreEqual(10, (await Mines.SetVeinFeeAsync(8, 1, 10)).Mine.Vein.FeePercent);
            Assert.AreEqual(10, (await Players.GetStateAsync(8)).MaxVeinFeePercent);
        }

        [TestMethod]
        public async Task NewMines_AreBornWithTheDefaultFee_AndTheOwnerCanGoBackToZero()
        {
            await SeedPlayerAsync(7);
            await SeedPlayerAsync(8);
            await GiveOresAsync(OreType.Quartz, 9000, 8);
            await GrantMineSlotAsync(1, 8);

            Assert.AreEqual(5, (await VeinRow(8)).FeePercent, "a mina do jogador novo");
            Assert.AreEqual(5, (await Mines.UnlockNextAsync(8)).Mine.Vein.FeePercent);
            Assert.AreEqual(5, (await VeinRow(8, 2)).FeePercent, "a do unlock");

            await AssertErrorAsync(ShardsErrorCode.VeinFeeChanged, () => OccupyAsync(7, 8)); // sem feePercent continua valendo 0
            Assert.AreEqual(5, (await OccupyPayingAsync(7, 8, 5)).FeePercent);
            Assert.AreEqual((5, 95), (Sum((await Veins.MineAsync(7, 100)).Fee), await InventoryOf(OreType.Quartz)));
            await Veins.LeaveAsync(7);

            Assert.AreEqual(0, (await Mines.SetVeinFeeAsync(8, 1, 0)).Mine.Vein.FeePercent);
            CollectionAssert.AreEqual(new[] { 0, 5 }, (await Players.GetStateAsync(8)).Mines.Select(m => m.Vein.FeePercent).ToArray(), "o 0% permanece, só na mina 1");
            Assert.AreEqual(0, (await OccupyAsync(7, 8)).FeePercent);
        }

        [TestMethod]
        public async Task OccupantWithoutAFixedFee_PaysNothing_EvenWithTheDefaultFeeInTheMine()
        {
            await SeedVisitAsync(0);
            await EditVeinAsync(8, v => (v.OccupantFee, v.FeePercent) = (null, 5)); // entrou antes da taxa; a migration mudou a mina

            var res = await Veins.MineAsync(7, 100);

            Assert.AreEqual((0, 100, 0), (Sum(res.Fee), Sum(res.Drops), res.Current!.FeePercent));
        }

        [TestMethod]
        [DataRow(-1, false)]
        [DataRow(0, true)]
        [DataRow(10, true)]
        [DataRow(11, false)]
        public void Config_DefaultFee_MustBeBetweenZeroAndTheLimit(int fee, bool valid)
        {
            Balance.Veins.DefaultFeePercent = fee;
            var result = new GameBalanceOptionsValidator().Validate(null, Balance);

            Assert.AreEqual(valid, result.Succeeded);
            if (!valid) StringAssert.Contains(result.Failures!.Single(), "Veins.DefaultFeePercent");
        }

        [TestMethod]
        public async Task Abandoned_HasNoFee()
        {
            await SeedAsync(7);
            var res = await Veins.MineAbandonedAsync(7, 50);
            Assert.IsEmpty(res.Fee);
            Assert.AreEqual(50, Sum(res.Drops));
        }

        [TestMethod]
        public async Task List_BreaksTheTieByFee_AndSortFeePutsItFirst()
        {
            await SeedAsync(7, 8, 9, 10);
            await Mines.SetVeinFeeAsync(8, 1, 10);
            await Mines.SetVeinFeeAsync(9, 1, 5);
            await EditVeinAsync(10, v => v.Remaining = 200);

            async Task<string> OrderAsync(string? sort) =>
                string.Join(" ", (await Veins.GetAsync(7, null, sort)).Available.Select(v => $"{v.Remaining}/{v.FeePercent}"));

            Assert.AreEqual("300/5 300/10 200/0", await OrderAsync(null));
            Assert.AreEqual("200/0 300/5 300/10", await OrderAsync("fee"));
            Assert.AreEqual("300/5 300/10 200/0", await OrderAsync("outra"));

            Balance.Veins.MaxItems = 1;
            Assert.AreEqual("200/0", await OrderAsync("Fee"), "a ordem vem antes do corte");
        }

        // ---------------------------------------------------------------- coleta

        [TestMethod]
        public async Task Collect_OnlyWithFee_DeliversIt_WithoutCountingAsACart()
        {
            await SeedVisitAsync(10);
            await Veins.MineAsync(7, 100);
            await SeedChainAsync(MissionType.FullCart, uid: 8);
            await using (var ctx = Db.CreateDbContext())
            {
                int id = (await ctx.Player.SingleAsync(p => p.UserId == 8)).Id;
                foreach (var type in new[] { DailyMissionType.Cart, DailyMissionType.Quartz }) ctx.DailyMission.Add(new DailyMissionDTO { PlayerId = id, Day = Rules.DailyDay, DailyType = type });
                await ctx.SaveChangesAsync();
            }

            var res = await Mines.CollectCartAsync(8, 1);

            Assert.AreEqual((0, 0, 10), (res.Total, Sum(res.Collected), Sum(res.Fee)));
            Assert.AreEqual(10, await InventoryOf(OreType.Quartz, 8));
            Assert.IsEmpty(res.Cart.Vein.Fee);
            Assert.IsEmpty(res.Missions);
            Assert.AreEqual(DailyMissionType.Quartz, res.DailyMissions.Single().Type);
            Assert.AreEqual(10, res.DailyMissions.Single().Progress);

            await AssertErrorAsync(ShardsErrorCode.CartEmpty, () => Mines.CollectCartAsync(8, 1));
        }

        [TestMethod]
        public async Task Collect_CartAndFeeTogether_StaySeparateInTheResponse()
        {
            await SeedVisitAsync(10);
            await Veins.MineAsync(7, 100);
            AdvanceSeconds(600); // 3 minérios no vagonete

            var res = await Mines.CollectCartAsync(8, 1);

            Assert.AreEqual((3, 3, 10), (res.Total, Sum(res.Collected), Sum(res.Fee)));
            Assert.AreEqual(13, res.Inventory.Single().Quantity);
        }

        [TestMethod]
        public async Task CartUpgradeAndProductionChange_DoNotDeliverTheFee()
        {
            await SeedVisitAsync(10);
            await Veins.MineAsync(7, 50);
            await GiveOresAsync(OreType.Quartz, 9000, 8);
            await SetSkillAsync(8, SkillType.CartCapacity, 1);

            Assert.AreEqual(5, Sum((await Mines.UpgradeCartAsync(8, 1)).Mine.Vein.Fee));
            Assert.AreEqual(5, Sum((await Mines.SetProductionAsync(8, 1, "Sapphire")).Mine.Vein.Fee));
        }

        // ---------------------------------------------------------------- Veio Profundo

        [TestMethod]
        public async Task Upgrade_NeedsSkillQuartzAndARemainingLevel()
        {
            await SeedAsync(8);
            await GiveOresAsync(OreType.Quartz, 99, 8);
            await AssertErrorAsync(ShardsErrorCode.VeinUpgradeLocked, () => Mines.UpgradeVeinAsync(8, 1));

            await SetSkillAsync(8, SkillType.VeinCapacity, 3);
            await AssertErrorAsync(ShardsErrorCode.NotEnoughResources, () => Mines.UpgradeVeinAsync(8, 1));
            Assert.AreEqual((300, 0), ((await VeinRow(8)).Capacity, (await VeinRow(8)).Level));
            Assert.AreEqual(99, await InventoryOf(OreType.Quartz, 8));

            await GiveOresAsync(OreType.Quartz, 501, 8);
            foreach ((int level, int size) in new[] { (1, 400), (2, 500), (3, 600) })
            {
                var res = await Mines.UpgradeVeinAsync(8, 1);
                Assert.AreEqual((level, size, size, level * 100), (res.Mine.Vein.Level, res.Mine.Vein.Capacity, res.Mine.Vein.Remaining, Sum(res.Spent)));
            }

            Assert.AreEqual(0, await InventoryOf(OreType.Quartz, 8));
            await AssertErrorAsync(ShardsErrorCode.VeinMaxLevel, () => Mines.UpgradeVeinAsync(8, 1));
        }

        [TestMethod]
        public async Task Upgrade_KeepsWhatHadRecovered_AndAddsTheDifference()
        {
            await SeedAsync(8);
            await AllowUpgradeAsync(1);
            await EditVeinAsync(8, v => v.Remaining = 100);

            AdvanceSeconds(SecondsPerPoint * 50.5);
            Assert.AreEqual(250, (await Mines.UpgradeVeinAsync(8, 1)).Mine.Vein.Remaining);

            // meio minério já tinha voltado; o que falta vem no ritmo novo (400 em 3 dias = 648 s cada)
            AdvanceSeconds(323);
            Assert.AreEqual(250, (await OwnVeinAsync(8)).Remaining);
            AdvanceSeconds(1);
            Assert.AreEqual(251, (await OwnVeinAsync(8)).Remaining);
            AdvanceSeconds(648 * 10);
            Assert.AreEqual(261, (await OwnVeinAsync(8)).Remaining);
        }

        [TestMethod]
        public async Task Upgrade_WhileOccupied_HelpsTheVisitorAtOnce()
        {
            await SeedVisitAsync(0);
            await AllowUpgradeAsync(1);
            await Veins.MineAsync(7, 60);
            AdvanceHours(24);

            Assert.AreEqual(340, (await Mines.UpgradeVeinAsync(8, 1)).Mine.Vein.Remaining);
            var current = (await Players.GetStateAsync(7)).CurrentVein!;
            Assert.AreEqual((340, 400), (current.Remaining, current.Capacity));
            Assert.AreEqual(Start.AddHours(72), current.ExpiresAtUtc);

            await Veins.LeaveAsync(7);
            AdvanceSeconds(648);
            Assert.AreEqual(341, (await OwnVeinAsync(8)).Remaining);
        }

        [TestMethod]
        public async Task Upgrade_AfterTheVacancyExpired_CountsTheRecoveryOnce()
        {
            await SeedVisitAsync(0);
            await AllowUpgradeAsync(1);
            await Veins.MineAsync(7, 100);
            await EditVeinAsync(8, v => v.Remaining = 100);

            AdvanceHours(72 + 24); // vence e recupera um dia: 100
            Assert.AreEqual(300, (await Mines.UpgradeVeinAsync(8, 1)).Mine.Vein.Remaining);
            AdvanceSeconds(648);
            Assert.AreEqual(301, (await OwnVeinAsync(8)).Remaining);
        }

        [TestMethod]
        [DataRow(0, 300)]
        [DataRow(3, 600)]
        public async Task AnySize_ReopensWithHalf_AndFillsInThreeDays(int level, int size)
        {
            await SeedAsync(7, 8);
            await AllowUpgradeAsync(level);
            for (int i = 0; i < level; i++) await Mines.UpgradeVeinAsync(8, 1);
            await EditVeinAsync(8, v => (v.Remaining, v.UpdatedAtUtc) = (0, Rules.UtcNow));

            async Task<int?> ListedAsync() => (await Veins.GetAsync(7, null)).Available.SingleOrDefault()?.Remaining;

            AdvanceHours(36);
            AdvanceSeconds(-1);
            Assert.IsNull(await ListedAsync());
            await AssertErrorAsync(ShardsErrorCode.VeinRecovering, () => OccupyAsync(7, 8));

            AdvanceSeconds(1);
            Assert.AreEqual(size / 2, await ListedAsync(), "a conta do banco");
            Assert.AreEqual(size / 2, (await OwnVeinAsync(8)).Remaining, "a conta de uma mina");

            AdvanceHours(36);
            AdvanceSeconds(-1);
            Assert.AreEqual(size - 1, await ListedAsync());
            AdvanceSeconds(1);
            Assert.AreEqual(size, await ListedAsync());
            Assert.AreEqual((size, size), ((await OccupyAsync(7, 8)).Remaining, (await VeinRow(8)).Capacity));
        }

        [TestMethod]
        public async Task State_ShowsTheNextUpgrade()
        {
            await SeedAsync(8);
            var locked = (await Players.GetStateAsync(8)).VeinUpgrades.Single();
            Assert.AreEqual((1, 0, 1, 400, false, false), (locked.MineNumber, locked.VeinLevel, locked.Next!.Level, locked.Next.Capacity, locked.Next.CanAfford, locked.Next.SkillAllows));
            Assert.AreEqual(100, locked.Next.Cost.Single().Quantity);

            await AllowUpgradeAsync(3);
            Assert.IsTrue((await Players.GetStateAsync(8)).VeinUpgrades.Single().Next is { CanAfford: true, SkillAllows: true });
            for (int i = 0; i < 3; i++) await Mines.UpgradeVeinAsync(8, 1);

            var max = (await Players.GetStateAsync(8)).VeinUpgrades.Single();
            Assert.AreEqual(3, max.VeinLevel);
            Assert.IsNull(max.Next);
        }

        // ---------------------------------------------------------------- skill, missões e configuração

        [TestMethod]
        public async Task Skill_NeedsLevel12AndThreeMineSlots()
        {
            await SeedAsync(8);
            async Task SetLevelAsync(int level)
            {
                await using var ctx = Db.CreateDbContext();
                var player = await ctx.Player.SingleAsync(p => p.UserId == 8);
                (player.Level, player.SkillPoints) = (level, 9);
                await ctx.SaveChangesAsync();
            }

            await SetLevelAsync(12);
            await GrantMineSlotAsync(1, 8);
            await AssertErrorAsync(ShardsErrorCode.SkillLocked, () => Skills.DistributeAsync(8, "VeinCapacity"));
            await GrantMineSlotAsync(1, 8);
            await SetLevelAsync(11);
            await AssertErrorAsync(ShardsErrorCode.SkillLocked, () => Skills.DistributeAsync(8, "VeinCapacity"));
            await SetLevelAsync(12);

            await SeedChainAsync(MissionType.VeinTraining, uid: 8);
            Assert.AreEqual(MissionType.VeinTraining, (await Skills.DistributeAsync(8, "VeinCapacity")).Missions.Single(m => m.Status == MissionStatus.Completed).Type);
            for (int i = 0; i < 2; i++) await Skills.DistributeAsync(8, "VeinCapacity");
            await AssertErrorAsync(ShardsErrorCode.SkillMaxLevel, () => Skills.DistributeAsync(8, "VeinCapacity"));
        }

        [TestMethod]
        public async Task Missions_CompleteByAction_OrAreBornCompleted()
        {
            await SeedAsync(8);
            await AllowUpgradeAsync(3);
            await SeedChainAsync(MissionType.VeinUpgrade, uid: 8);
            Assert.AreEqual(MissionType.VeinUpgrade, (await Mines.UpgradeVeinAsync(8, 1)).Missions.Single().Type);

            // quem ampliou antes de resgatar a anterior: a segunda já nasce concluída no resgate
            await using (var ctx = Db.CreateDbContext())
            {
                ctx.PlayerMission.Remove(await ctx.PlayerMission.SingleAsync(m => m.MissionType == MissionType.VeinUpgrade));
                await ctx.SaveChangesAsync();
            }
            await SeedChainAsync(MissionType.VeinTraining, MissionStatus.Completed, 8);
            var claimed = await Missions.ClaimAsync(8, "VeinTraining");
            Assert.AreEqual(MissionStatus.Completed, claimed.Missions.Single(m => m.Type == MissionType.VeinUpgrade).Status);
        }

        [TestMethod]
        public async Task Missions_ReachWhoIsAlreadyPastThem()
        {
            await SeedAsync(8);
            await SeedChainAsync(MissionType.FirstAttack, uid: 8);
            await using (var ctx = Db.CreateDbContext())
            {
                ctx.PlayerMission.RemoveRange(ctx.PlayerMission.Where(m => m.MissionType == MissionType.VeinTraining || m.MissionType == MissionType.VeinUpgrade));
                await ctx.SaveChangesAsync();
            }

            var missions = (await Players.GetStateAsync(8)).Missions;
            CollectionAssert.AreEquivalent(new[] { MissionType.FirstAttack, MissionType.VeinTraining }, missions.Select(m => m.Type).ToArray());
        }

        [TestMethod]
        public void Config_ChecksTheVeinUpgrades()
        {
            string Failures(params VeinUpgradeOptions[] upgrades)
            {
                Balance.VeinUpgrades = [.. upgrades];
                return string.Join(" ", new GameBalanceOptionsValidator().Validate(null, Balance).Failures ?? []);
            }

            StringAssert.Contains(Failures(new VeinUpgradeOptions { Level = 1, Capacity = 300 }), "VeinUpgrades[1]: Capacity");
            StringAssert.Contains(Failures(new VeinUpgradeOptions { Level = 2, Capacity = 400 }), "VeinUpgrades: os níveis");
            StringAssert.Contains(Failures(new VeinUpgradeOptions { Level = 1, Capacity = 500 }, new VeinUpgradeOptions { Level = 2, Capacity = 400 }), "VeinUpgrades[2]: Capacity");
        }
    }
}
