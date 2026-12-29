using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>
    /// Os veios. O jogador 7 minera; 8, 9 e 10 são os outros. O que depende do banco (cascata, índice único e disputa da vaga)
    /// está em ShardsDataRepoTests.
    /// </summary>
    [TestClass]
    public partial class VeinTests : ShardsServiceTestBase
    {
        private const int SecondsPerPoint = 864; // 100 por dia

        private VeinService Veins => new(Db, Rules, new ShardsMapper(Rules));

        private static async Task AssertErrorAsync(ShardsErrorCode code, Func<Task> action) =>
            Assert.AreEqual(code, (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code);

        /// <summary>Jogadores com a mina 1 em 0%, para cada teste ligar a taxa só quando ela importa. A taxa com que a mina nasce tem testes próprios.</summary>
        private async Task SeedAsync(params int[] uids)
        {
            foreach (int uid in uids)
            {
                await SeedPlayerAsync(uid);
                await EditVeinAsync(uid, v => v.FeePercent = 0);
            }
        }

        private async Task<OccupyVeinReq> MineOfAsync(int uid, int mine = 1) => new() { OwnerId = (await PlayerRow(uid)).PublicId.ToString(), MineNumber = mine };

        private async Task<VeinRes> OccupyAsync(int uid, int ownerUid, int mine = 1) => (await Veins.OccupyAsync(uid, await MineOfAsync(ownerUid, mine))).Current;

        private async Task<MineVeinDTO> VeinRow(int ownerUid, int mine = 1)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.MineVein.AsNoTracking().SingleAsync(v => v.Mine!.Owner!.UserId == ownerUid && v.Mine.MineNumber == mine);
        }

        private async Task EditVeinAsync(int ownerUid, Action<MineVeinDTO> edit)
        {
            await using var ctx = Db.CreateDbContext();
            edit(await ctx.MineVein.SingleAsync(v => v.Mine!.Owner!.UserId == ownerUid && v.Mine.MineNumber == 1));
            await ctx.SaveChangesAsync();
        }

        private async Task SetProductionAsync(int uid, OreType ore)
        {
            await using var ctx = Db.CreateDbContext();
            (await ctx.Mine.SingleAsync(m => m.Owner!.UserId == uid && m.MineNumber == 1)).ProductionType = ore;
            await ctx.SaveChangesAsync();
        }

        private async Task SetSkillAsync(int uid, SkillType type, int level)
        {
            await using var ctx = Db.CreateDbContext();
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = (await ctx.Player.SingleAsync(p => p.UserId == uid)).Id, SkillType = type, Level = level });
            await ctx.SaveChangesAsync();
        }

        private async Task SetDailyAsync(params DailyMissionType[] types)
        {
            await using var ctx = Db.CreateDbContext();
            int id = (await ctx.Player.SingleAsync(p => p.UserId == 7)).Id;
            foreach (var type in types) ctx.DailyMission.Add(new DailyMissionDTO { PlayerId = id, Day = Rules.DailyDay, DailyType = type });
            await ctx.SaveChangesAsync();
        }

        private void AdvanceSeconds(double seconds) => Time.Advance(TimeSpan.FromSeconds(seconds));

        private void AdvanceHours(double hours) => Time.Advance(TimeSpan.FromHours(hours));

        private async Task<OwnVeinRes> OwnVeinAsync(int uid) => (await Players.GetStateAsync(uid)).Mines[0].Vein;

        // ---------------------------------------------------------------- ocupação

        [TestMethod]
        public async Task Occupy_ReturnsTheVein_AndBothSidesSeeIt()
        {
            await SeedAsync(7, 8);
            await SetProductionAsync(8, OreType.Ruby);

            var current = await OccupyAsync(7, 8);

            Assert.AreEqual((await PlayerRow(8)).PublicId, current.Owner.PublicId);
            Assert.AreEqual((1, OreType.Ruby, 300, 300), (current.MineNumber, current.OreType, current.Remaining, current.Capacity));
            Assert.AreEqual(Start, current.OccupiedAtUtc);
            Assert.AreEqual(Start.AddHours(72), current.ExpiresAtUtc);

            Assert.AreEqual(current, (await Players.GetStateAsync(7)).CurrentVein);
            Assert.AreEqual(current, (await Veins.GetAsync(7, null)).Current);
            Assert.AreEqual((await PlayerRow(7)).PublicId, (await OwnVeinAsync(8)).Occupant!.PublicId);
            Assert.IsNull((await Players.GetStateAsync(8)).CurrentVein);
        }

        [TestMethod]
        public async Task Occupy_TakenMine_ThrowsVeinOccupied()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(9, 8);
            await AssertErrorAsync(ShardsErrorCode.VeinOccupied, () => OccupyAsync(7, 8));
        }

        [TestMethod]
        public async Task Occupy_AnotherMine_FreesTheOldOne()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);
            await OccupyAsync(7, 9);

            Assert.IsNull((await VeinRow(8)).OccupantId);
            Assert.IsNotNull((await VeinRow(9)).OccupantId);
        }

        [TestMethod]
        public async Task Occupy_WhenTheNewOneFails_StaysInTheOldOne()
        {
            await SeedAsync(7, 8, 9, 10);
            await OccupyAsync(10, 9);
            var before = await OccupyAsync(7, 8);

            await AssertErrorAsync(ShardsErrorCode.VeinOccupied, () => OccupyAsync(7, 9));
            Assert.AreEqual(before, (await Veins.GetAsync(7, null)).Current);
        }

        [TestMethod]
        public async Task Occupy_TheSameMine_DoesNotRenewTheDeadline()
        {
            await SeedAsync(7, 8);
            var first = await OccupyAsync(7, 8);
            AdvanceHours(10);
            Assert.AreEqual(first, await OccupyAsync(7, 8));
        }

        [TestMethod]
        public async Task Occupy_OwnMine_ThrowsOwnVein()
        {
            await SeedAsync(7);
            await AssertErrorAsync(ShardsErrorCode.OwnVein, () => OccupyAsync(7, 7));
        }

        [TestMethod]
        public async Task Occupy_UnknownOwnerOrMine_ThrowsVeinNotFound()
        {
            await SeedAsync(7, 8);
            await AssertErrorAsync(ShardsErrorCode.VeinNotFound, () => OccupyAsync(7, 8, mine: 2));
            await AssertErrorAsync(ShardsErrorCode.VeinNotFound, () => Veins.OccupyAsync(7, null));
            await AssertErrorAsync(ShardsErrorCode.VeinNotFound, () => Veins.OccupyAsync(7, new OccupyVeinReq { OwnerId = "x", MineNumber = 1 }));
            await AssertErrorAsync(ShardsErrorCode.VeinNotFound, () => Veins.OccupyAsync(7, new OccupyVeinReq { OwnerId = Guid.NewGuid().ToString(), MineNumber = 1 }));
        }

        [TestMethod]
        public async Task Occupy_NeedsHalfOfTheVein()
        {
            await SeedAsync(7, 8);
            await EditVeinAsync(8, v => v.Remaining = 149);
            await AssertErrorAsync(ShardsErrorCode.VeinRecovering, () => OccupyAsync(7, 8));

            await EditVeinAsync(8, v => v.Remaining = 150);
            Assert.AreEqual(150, (await OccupyAsync(7, 8)).Remaining);
        }

        [TestMethod]
        public async Task Vacancy_ExpiresAfter72Hours()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);

            AdvanceHours(71.9);
            Assert.IsFalse((await Veins.GetAsync(9, null)).Available.Any(v => v.Owner.PublicId == PublicIdOf(8)));
            AdvanceHours(0.1);
            Assert.IsTrue((await Veins.GetAsync(9, null)).Available.Any(v => v.Owner.PublicId == PublicIdOf(8)));
            Assert.IsNull((await Veins.GetAsync(7, null)).Current);
            Assert.IsNull((await OwnVeinAsync(8)).Occupant);
            await AssertErrorAsync(ShardsErrorCode.NoVein, () => Veins.MineAsync(7, 1));

            await OccupyAsync(9, 8);
            await OccupyAsync(7, 9);
            Assert.AreEqual((await PlayerRow(9)).Id, (await VeinRow(8)).OccupantId);
        }

        [TestMethod]
        public async Task ExpiredVacancy_IsClearedWhenThePlayerOccupiesAnother_OrTheSameAgain()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);
            AdvanceHours(72);

            Assert.AreEqual(Start.AddHours(144), (await OccupyAsync(7, 8)).ExpiresAtUtc);
            AdvanceHours(72);
            await OccupyAsync(7, 9);
            Assert.IsNull((await VeinRow(8)).OccupantId);
        }

        [TestMethod]
        public async Task Mining_RenewsTheDeadline()
        {
            await SeedAsync(7, 8);
            await OccupyAsync(7, 8);
            AdvanceHours(71);
            Assert.AreEqual(Start.AddHours(71 + 72), (await Veins.MineAsync(7, 1)).Current!.ExpiresAtUtc);
        }

        [TestMethod]
        public async Task ProductionChange_OnlyReachesTheNextVisitor()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);
            await GiveOresAsync(OreType.Quartz, 5000, 8);
            await Mines.SetProductionAsync(8, 1, "Ruby");

            var mined = await Veins.MineAsync(7, 5);
            Assert.AreEqual(OreType.Quartz, mined.Drops.Single().OreType);
            Assert.AreEqual(OreType.Quartz, mined.Current!.OreType);

            await Veins.LeaveAsync(7);
            Assert.AreEqual(OreType.Ruby, (await OccupyAsync(9, 8)).OreType);
        }

        [TestMethod]
        public async Task Leave_FreesTheMine_AndIsHarmlessWithoutOne()
        {
            await SeedAsync(7, 8);
            Assert.IsFalse(await Veins.LeaveAsync(7));
            await OccupyAsync(7, 8);
            Assert.IsTrue(await Veins.LeaveAsync(7));
            Assert.IsNull((await OwnVeinAsync(8)).Occupant);
            await AssertErrorAsync(ShardsErrorCode.NoVein, () => Veins.MineAsync(7, 1));
        }

        // ---------------------------------------------------------------- mineração

        [TestMethod]
        public async Task Mine_GoesToTheInventory_AndLeavesTheOwnersCartAlone()
        {
            await SeedAsync(7, 8);
            await OccupyAsync(7, 8);
            AdvanceHours(1);
            int cart = (await Players.GetStateAsync(8)).Mines[0].CartAmount;

            var res = await Veins.MineAsync(7, 10);

            Assert.AreEqual((10, false, 10, 290), (res.Mined, res.Depleted, res.XpGained, res.Current!.Remaining));
            Assert.AreEqual(90, res.Player.Energy);
            Assert.AreEqual(10, res.Inventory.Single().Quantity);
            Assert.AreEqual(10, await InventoryOf(OreType.Quartz));

            var owner = await Players.GetStateAsync(8);
            Assert.AreEqual(cart, owner.Mines[0].CartAmount);
            Assert.AreEqual(290, owner.Mines[0].Vein.Remaining);
            Assert.IsEmpty(owner.Inventory);
        }

        [TestMethod]
        public async Task Mine_MoreThanWhatIsLeft_ChargesOnlyThat_AndFreesTheMine()
        {
            await SeedAsync(7, 8);
            await OccupyAsync(7, 8);
            await EditVeinAsync(8, v => v.Remaining = 4);
            await SeedPlayerAsync(7, energy: 5, lastEnergyUpdate: Start);

            var res = await Veins.MineAsync(7, 100);

            Assert.AreEqual((4, true, 1), (res.Mined, res.Depleted, res.Player.Energy));
            Assert.IsNull(res.Current);
            var row = await VeinRow(8);
            Assert.AreEqual(0, row.Remaining);
            Assert.IsNull(row.OccupantId);
        }

        [TestMethod]
        public async Task Mine_WithoutEnergyOrWithInvalidTimes_ChangesNothing()
        {
            await SeedAsync(7, 8);
            await OccupyAsync(7, 8);
            await SeedPlayerAsync(7, energy: 5, lastEnergyUpdate: Start);

            await AssertErrorAsync(ShardsErrorCode.NotEnoughEnergy, () => Veins.MineAsync(7, 6));
            foreach (int times in new[] { 0, 101 })
            {
                await AssertErrorAsync(ShardsErrorCode.InvalidTimes, () => Veins.MineAsync(7, times));
                await AssertErrorAsync(ShardsErrorCode.InvalidTimes, () => Veins.MineAbandonedAsync(7, times));
            }

            Assert.AreEqual(300, (await VeinRow(8)).Remaining);
            Assert.AreEqual(5, (await PlayerRow()).Energy);
        }

        [TestMethod]
        public async Task Mine_DoubleDrop_DoesNotSpendMoreOfTheVein()
        {
            await SeedAsync(7, 8);
            await SetSkillAsync(7, SkillType.DoubleDrop, 5);
            await OccupyAsync(7, 8);

            var res = await Veins.MineAsync(7, 10);

            Assert.AreEqual((10, 20, 290), (res.DoubleDrops, res.Drops.Single().Quantity, res.Current!.Remaining));
        }

        [TestMethod]
        public async Task Mine_CountsForMissionsDailiesAndCollection()
        {
            await SeedAsync(7, 8);
            await SeedChainAsync(MissionType.Collector);
            await SetDailyAsync(DailyMissionType.Energy, DailyMissionType.Quartz, DailyMissionType.Gems);
            await GiveOresAsync(OreType.Sapphire, 1);
            await GiveOresAsync(OreType.Emerald, 1);
            await SetProductionAsync(8, OreType.Ruby);
            await OccupyAsync(7, 8);

            Random.Value = 0.5;
            var res = await Veins.MineAsync(7, 12);
            Assert.AreEqual(OreType.Ruby, res.Drops.Single().OreType);
            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.Collector).Status);
            Assert.AreEqual(12, res.DailyMissions.Single(m => m.Type == DailyMissionType.Energy).Progress);
            Assert.AreEqual(12, res.DailyMissions.Single(m => m.Type == DailyMissionType.Gems).Progress);
            Assert.IsFalse(res.DailyMissions.Any(m => m.Type == DailyMissionType.Quartz));

            var card = (await Players.GetStateAsync(7)).Collection.Single(c => c.OreType == OreType.Ruby);
            Assert.IsTrue(card.Stages.Single(s => s.Stage == ItemStage.Raw).Obtained);
        }

        // ---------------------------------------------------------------- mina abandonada

        [TestMethod]
        public async Task Abandoned_AloneOnTheServer_IsOpenAndCounts()
        {
            await SeedAsync(7);
            await SetDailyAsync(DailyMissionType.Energy, DailyMissionType.Quartz);
            Assert.AreEqual(OreType.Quartz, (await Veins.GetAsync(7, null)).AbandonedMine!.OreType);

            var res = await Veins.MineAbandonedAsync(7, 10);

            Assert.AreEqual((10, false, 90), (res.Mined, res.Depleted, res.Player.Energy));
            Assert.IsNull(res.Current);
            Assert.AreEqual(OreType.Quartz, res.Drops.Single().OreType);
            Assert.AreEqual(10, res.Inventory.Single().Quantity);
            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.FirstPickaxe).Status);
            Assert.IsTrue(res.DailyMissions.All(m => m.Progress == 10));
            Assert.HasCount(2, res.DailyMissions);
        }

        [TestMethod]
        public async Task Abandoned_IsClosed_WithAnOpenMineOrWhileOccupying()
        {
            await SeedAsync(7, 8);
            await AssertClosedAsync();
            await OccupyAsync(7, 8);
            await AssertClosedAsync();

            async Task AssertClosedAsync()
            {
                Assert.IsNull((await Veins.GetAsync(7, null)).AbandonedMine);
                await AssertErrorAsync(ShardsErrorCode.AbandonedMineClosed, () => Veins.MineAbandonedAsync(7, 1));
                Assert.AreEqual(100, (await PlayerRow()).Energy);
            }
        }

        [TestMethod]
        public async Task Abandoned_IsOpen_WhenEveryOtherMineIsTakenOrRecovering_ForSeveralPlayers()
        {
            await SeedAsync(7, 8, 9, 10);
            await OccupyAsync(8, 9);
            foreach (int uid in new[] { 7, 8, 10 }) await EditVeinAsync(uid, v => v.Remaining = 149);

            Assert.IsNotNull((await Veins.GetAsync(7, null)).AbandonedMine);
            var both = await Task.WhenAll(Veins.MineAbandonedAsync(7, 5), Veins.MineAbandonedAsync(10, 5));
            Assert.IsTrue(both.All(r => r.Mined == 5));
        }

        [TestMethod]
        public async Task Abandoned_IgnoresTheOreFilter()
        {
            await SeedAsync(7, 8);
            var res = await Veins.GetAsync(7, "ruby");
            Assert.IsEmpty(res.Available);
            Assert.IsNull(res.AbandonedMine);
        }

        // ---------------------------------------------------------------- recuperação

        [TestMethod]
        public async Task Recovery_StopsWhileOccupied_AndRunsAfterwards()
        {
            await SeedAsync(7, 8);
            await OccupyAsync(7, 8);
            await Veins.MineAsync(7, 100);

            AdvanceHours(24);
            Assert.AreEqual(200, (await OwnVeinAsync(8)).Remaining);

            await Veins.LeaveAsync(7);
            AdvanceSeconds(SecondsPerPoint - 1);
            Assert.AreEqual(200, (await OwnVeinAsync(8)).Remaining);
            AdvanceSeconds(1);
            Assert.AreEqual(201, (await OwnVeinAsync(8)).Remaining);
            AdvanceHours(24 * 10);
            Assert.AreEqual(300, (await OwnVeinAsync(8)).Remaining);
        }

        [TestMethod]
        public async Task Recovery_OfAnExpiredVacancy_CountsFromTheExpiration()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);
            AdvanceHours(5);
            await Veins.MineAsync(7, 100);

            AdvanceHours(72);
            Assert.AreEqual(200, (await OwnVeinAsync(8)).Remaining);
            AdvanceHours(24);
            Assert.AreEqual(300, (await OwnVeinAsync(8)).Remaining);

            await EditVeinAsync(8, v => v.Remaining = 100);
            Assert.AreEqual(200, (await Veins.GetAsync(9, null)).Available.Single(v => v.Owner.PublicId == PublicIdOf(8)).Remaining, "a conta do banco é a mesma");
            Assert.AreEqual(200, (await OccupyAsync(9, 8)).Remaining);
        }

        [TestMethod]
        public async Task Recovery_KeepsThePartialRest_AcrossReadsAndOccupations()
        {
            await SeedAsync(7, 8);
            await EditVeinAsync(8, v => v.Remaining = 200);

            AdvanceSeconds(SecondsPerPoint * 1.6);
            for (int i = 0; i < 3; i++) Assert.AreEqual(201, (await OwnVeinAsync(8)).Remaining);

            // 0,6 de minério já acumulado atravessa a ocupação e a mineração
            await OccupyAsync(7, 8);
            AdvanceHours(3);
            await Veins.MineAsync(7, 1);
            AdvanceHours(3);
            await Veins.LeaveAsync(7);
            Assert.AreEqual(200, (await OwnVeinAsync(8)).Remaining);
            AdvanceSeconds(SecondsPerPoint * 0.4);
            Assert.AreEqual(201, (await OwnVeinAsync(8)).Remaining);
        }

        [TestMethod]
        public async Task DeletedVisitor_LeavesAFreeMine_EvenWithTheOldColumns()
        {
            await SeedAsync(7, 8, 9);
            await OccupyAsync(7, 8);
            await Veins.MineAsync(7, 100);
            await EditVeinAsync(8, v => v.OccupantId = null); // o que o SetNull do banco faz

            AdvanceHours(24);
            Assert.AreEqual(300, (await OwnVeinAsync(8)).Remaining);
            Assert.IsNull((await OwnVeinAsync(8)).Occupant);
            Assert.AreEqual(300, (await OccupyAsync(9, 8)).Remaining);
        }

        // ---------------------------------------------------------------- lista

        [TestMethod]
        public async Task List_SkipsOwnTakenAndRecovering_AndOrdersByRemaining()
        {
            await SeedAsync(7, 8, 9, 10, 11, 12);
            await OccupyAsync(12, 8);
            await EditVeinAsync(9, v => v.Remaining = 149);
            await EditVeinAsync(10, v => v.Remaining = 150);
            await EditVeinAsync(11, v => v.Remaining = 250);

            var list = (await Veins.GetAsync(7, null)).Available;
            CollectionAssert.AreEqual(new[] { PublicIdOf(12), PublicIdOf(11), PublicIdOf(10) }, list.Select(v => v.Owner.PublicId).ToArray());
            CollectionAssert.AreEqual(new[] { 300, 250, 150 }, list.Select(v => v.Remaining).ToArray());
        }

        [TestMethod]
        public async Task List_FiltersByOre_AndRejectsAnUnknownOne()
        {
            await SeedAsync(7, 8, 9);
            await SetProductionAsync(9, OreType.Ruby);

            Assert.AreEqual(PublicIdOf(9), (await Veins.GetAsync(7, "Ruby")).Available.Single().Owner.PublicId);
            Assert.HasCount(2, (await Veins.GetAsync(7, "")).Available);
            await AssertErrorAsync(ShardsErrorCode.InvalidProduction, () => Veins.GetAsync(7, "Nope"));
        }

        [TestMethod]
        public async Task List_RespectsTheLimit_AndTheTieChangesByPlayer()
        {
            int[] uids = Enumerable.Range(20, 15).ToArray();
            await SeedAsync([7, 8, .. uids]);
            Balance.Veins.MaxItems = 5;

            async Task<string> ListAsync(int uid) => string.Join(",", (await Veins.GetAsync(uid, null)).Available.Select(v => v.Owner.PublicId));
            string first = await ListAsync(7);

            Assert.HasCount(5, first.Split(','));
            Assert.AreEqual(first, await ListAsync(7), "a mesma ordem no mesmo dia");
            Assert.AreNotEqual(first, await ListAsync(8));
        }

        [TestMethod]
        public async Task List_HasNoPrivateField_AndWritesNothing()
        {
            await SeedAsync(7, 8, 9);
            await Mines.RenameAsync(8, 1, "Segredo");
            await Mines.RenameAsync(9, 1, "Segredo");
            await OccupyAsync(7, 8);
            var before = JsonSerializer.Serialize(await VeinRow(9));
            AdvanceHours(1);

            string json = JsonSerializer.Serialize(await Veins.GetAsync(7, null), new JsonSerializerOptions(JsonSerializerDefaults.Web));

            foreach (string name in new[] { "userId", "\"id\"", "playerId", "mineId", "occupantId", "email", "Segredo" })
                Assert.IsFalse(json.Contains(name, StringComparison.OrdinalIgnoreCase), name);
            Assert.AreEqual(before, JsonSerializer.Serialize(await VeinRow(9)));
        }

        // ---------------------------------------------------------------- dados e configuração

        [TestMethod]
        public async Task NewMines_AreBornWithAFullVein_AndEveryMineResponseHasIt()
        {
            await SeedAsync(7);
            Assert.AreEqual(300, (await VeinRow(7)).Remaining);

            await GiveOresAsync(OreType.Quartz, 9000);
            await GrantMineSlotAsync();
            Assert.AreEqual(300, (await Mines.UnlockNextAsync(7)).Mine.Vein.Remaining);
            Assert.AreEqual(300, (await VeinRow(7, 2)).Remaining);

            await EditVeinAsync(7, v => v.Remaining = 120);
            await SetSkillAsync(7, SkillType.CartCapacity, 1);
            AdvanceSeconds(600);
            Assert.AreEqual(120, (await Mines.CollectCartAsync(7, 1)).Cart.Vein.Remaining);
            Assert.AreEqual(120, (await Mines.RenameAsync(7, 1, "A")).Mine.Vein.Remaining);
            Assert.AreEqual(120, (await Mines.UpgradeCartAsync(7, 1)).Mine.Vein.Remaining);
            Assert.AreEqual(120, (await Mines.SetProductionAsync(7, 1, "Sapphire")).Mine.Vein.Remaining);
        }

        [TestMethod]
        public async Task State_CreatesTheVeinOfAMineThatHasNone()
        {
            await SeedAsync(7);
            await using (var ctx = Db.CreateDbContext())
            {
                ctx.MineVein.Remove(await ctx.MineVein.SingleAsync());
                await ctx.SaveChangesAsync();
            }

            Assert.AreEqual(300, (await OwnVeinAsync(7)).Remaining);
            Assert.AreEqual(300, (await VeinRow(7)).Remaining);
        }

        [TestMethod]
        public async Task OldStoredOres_ComeOutWholeInTheCollection()
        {
            await SeedAsync(7);
            await using (var ctx = Db.CreateDbContext())
            {
                (await ctx.Mine.SingleAsync()).StoredOres = new() { [OreType.Quartz] = 30, [OreType.Ruby] = 12 };
                await ctx.SaveChangesAsync();
            }

            Assert.AreEqual(42, (await Mines.CollectCartAsync(7, 1)).Total);
            Assert.AreEqual(30, await InventoryOf(OreType.Quartz));
            Assert.AreEqual(12, await InventoryOf(OreType.Ruby));
        }

        [TestMethod]
        public void Config_IsValid_AndEachFieldIsChecked()
        {
            var validator = new GameBalanceOptionsValidator();
            Assert.IsTrue(validator.Validate(null, Balance).Succeeded);

            Balance.Veins = new VeinsOptions { Capacity = 0, RecoveryDays = 0, MaxFeePercent = 101, DefaultFeePercent = -1, ReopenPercent = 1.1, VacancyHours = 0, MaxItems = 0, AbandonedProduction = OreType.Amethyst };
            string failures = string.Join(" ", validator.Validate(null, Balance).Failures!);
            foreach (string field in new[] { "Capacity", "RecoveryDays", "MaxFeePercent", "DefaultFeePercent", "ReopenPercent", "VacancyHours", "MaxItems", "AbandonedProduction" })
                StringAssert.Contains(failures, $"Veins.{field}");
        }

        private Guid PublicIdOf(int uid)
        {
            using var ctx = Db.CreateDbContext();
            return ctx.Player.Single(p => p.UserId == uid).PublicId;
        }
    }
}
