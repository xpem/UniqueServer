using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Errors;

namespace ShardsTests
{
    /// <summary>A mineração ativa enche o vagonete (por tipo de minério) e o inventário só recebe na coleta.</summary>
    [TestClass]
    public class MineCartStorageTests : ShardsServiceTestBase
    {
        private async Task<MineDTO> MineRow(int mineNumber = 1)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.Mine.AsNoTracking().SingleAsync(m => m.MineNumber == mineNumber);
        }

        private async Task SetSkillAsync(SkillType type, int level, int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            var skill = await ctx.PlayerSkill.FirstOrDefaultAsync(s => s.PlayerId == player.Id && s.SkillType == type);
            if (skill is null) ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = type, Level = level });
            else skill.Level = level;
            await ctx.SaveChangesAsync();
        }

        [TestMethod]
        public async Task Mining_AddsToTheCart_AndLeavesTheInventoryAlone()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;

            var res = await Mines.MineAsync(7, 1, 7);

            Assert.AreEqual(7, res.Drops.Sum(d => d.Quantity));
            Assert.AreEqual(7, res.Cart.CartAmount, "cart.cartAmount já traz os drops");
            Assert.AreEqual(1, res.Cart.MineNumber);
            Assert.AreEqual(0, await InventoryOf(OreType.Quartz));
            Assert.AreEqual(7, (await MineRow()).StoredAmount);
            Assert.AreEqual(7, (await Players.GetStateAsync(7)).Mines.Single().CartAmount, "o state também soma o minerado");
        }

        [TestMethod]
        public async Task Mining_StillCountsEnergyXpAndFirstPickaxe_WithoutWaitingForTheCollect()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;

            var res = await Mines.MineAsync(7, 1, 10);

            Assert.AreEqual(90, res.Player.Energy);
            Assert.AreEqual(10, res.XpGained);
            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.FirstPickaxe).Status);
        }

        [TestMethod]
        public async Task MoreTimesThanTheFreeSpace_IsCartFull_AndChangesNothing()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 95);

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.MineAsync(7, 1, 6));

            Assert.AreEqual(ShardsErrorCode.CartFull, ex.Code);
            Assert.AreEqual(400, ShardsErrors.StatusCodeOf(ex.Code));
            Assert.AreEqual(5, (await PlayerRow()).Energy, "a energia não é gasta");
            Assert.AreEqual(95, (await MineRow()).StoredAmount, "nada é gravado");

            await Mines.MineAsync(7, 1, 5); // o que cabe ainda passa
            Assert.AreEqual(100, (await MineRow()).StoredAmount);
        }

        [TestMethod]
        public async Task AutoProduction_SharesTheSameCeiling()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            Time.Advance(TimeSpan.FromMinutes(10)); // 3 da produção automática: sobram 97 de espaço

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.MineAsync(7, 1, 98));
            Assert.AreEqual(ShardsErrorCode.CartFull, ex.Code);

            var res = await Mines.MineAsync(7, 1, 97);

            Assert.AreEqual(100, res.Cart.CartAmount);
        }

        [TestMethod]
        public async Task FullOfStoredOre_StopsTheAutoProduction()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 100);
            Time.Advance(TimeSpan.FromDays(1));

            var state = (await Players.GetStateAsync(7)).Mines.Single();
            Assert.AreEqual(100, state.CartAmount, "o tempo parado não rende além da capacidade");

            var collected = await Mines.CollectCartAsync(7, 1);
            Assert.AreEqual(100, collected.Total);
        }

        [TestMethod]
        public async Task CartFullAt_ConsidersTheSpaceLeftByTheStoredOre()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            var res = await Mines.MineAsync(7, 1, 67);

            // sobram 33 de espaço: a produção automática (0,33/min) enche em 100 minutos
            Assert.AreEqual(Time.Now.UtcDateTime.AddMinutes(100), res.Cart.CartFullAtUtc);
        }

        [TestMethod]
        public async Task DoubleDropExtra_DoesNotTakeSpace_AndMayExceedTheCapacity()
        {
            int playerId = await SeedPlayerAsync();
            await SetSkillAsync(SkillType.DoubleDrop, 1);
            Random.Value = 0.10; // aciona o drop em dobro; quartzo

            var res = await Mines.MineAsync(7, 1, 100);

            Assert.AreEqual(200, res.Drops.Sum(d => d.Quantity), "nenhum minério sorteado se perde");
            Assert.AreEqual(200, res.Cart.CartAmount);
            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.MineAsync(7, 1, 1));
            Assert.AreEqual(ShardsErrorCode.CartFull, ex.Code);
            Assert.AreNotEqual(0, playerId);
        }

        [TestMethod]
        public async Task Collect_DeliversStoredAndAuto_ZeroesBoth()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 5);
            Time.Advance(TimeSpan.FromMinutes(10)); // +3 automáticos

            var res = await Mines.CollectCartAsync(7, 1);

            Assert.AreEqual(8, res.Total);
            Assert.AreEqual(8, res.Collected.Sum(c => c.Quantity));
            Assert.AreEqual(8, await InventoryOf(OreType.Quartz));
            Assert.AreEqual(0, res.Cart.CartAmount);
            var row = await MineRow();
            Assert.AreEqual(0, row.StoredAmount);
            Assert.AreEqual(Time.Now.UtcDateTime, row.LastCartCollectionUtc);

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.CollectCartAsync(7, 1));
            Assert.AreEqual(ShardsErrorCode.CartEmpty, ex.Code);
        }

        [TestMethod]
        public async Task Collect_DeliversTheStoredOreByType_WithoutRollingAgain()
        {
            await SeedPlayerAsync();
            await GiveOresAsync(OreType.Quartz, 500);
            await Mines.SetProductionAsync(7, 1, "Sapphire");
            Random.Value = 0.0; // safira
            await Mines.MineAsync(7, 1, 4);
            Random.Value = 0.95; // o sorteio agora daria quartzo; o guardado não é sorteado de novo

            var res = await Mines.CollectCartAsync(7, 1);

            Assert.AreEqual(OreType.Sapphire, res.Collected.Single().OreType);
            Assert.AreEqual(4, res.Collected.Single().Quantity);
            Assert.AreEqual(4, await InventoryOf(OreType.Sapphire));
        }

        [TestMethod]
        public async Task Collect_AtFullCapacity_CompletesFullCart_EvenWithOnlyStoredOre()
        {
            await SeedPlayerAsync();
            await ActivateFullCartAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 100);

            var res = await Mines.CollectCartAsync(7, 1);

            var mission = res.Missions.Single(m => m.Type == MissionType.FullCart);
            Assert.AreEqual(MissionStatus.Completed, mission.Status);
        }

        [TestMethod]
        public async Task SetProduction_DeliversTheStoredOre_AndPaysWithIt()
        {
            await SeedPlayerAsync();
            await GiveOresAsync(OreType.Quartz, 148);
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 5); // 5 quartzos guardados: 148 + 5 = 153

            var res = await Mines.SetProductionAsync(7, 1, "Sapphire");

            Assert.AreEqual(5, res.Collected.Single().Quantity);
            Assert.AreEqual(3, res.Inventory.Single().Quantity, "153 menos 150 do custo");
            Assert.AreEqual(0, res.Mine.CartAmount);
            Assert.AreEqual(0, (await MineRow()).StoredAmount);
        }

        [TestMethod]
        public async Task UpgradeCart_DeliversTheStoredOre_AndPaysWithIt()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.CartCapacity, 1);
            await GiveOresAsync(OreType.Quartz, 297);
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 4); // 297 + 4 = 301

            var res = await Mines.UpgradeCartAsync(7, 1);

            Assert.AreEqual(4, res.Collected.Single().Quantity);
            Assert.AreEqual(1, res.Inventory.Single().Quantity, "301 menos 300 do custo");
            Assert.AreEqual(150, res.Mine.CartCapacity);
            Assert.AreEqual(0, res.Mine.CartAmount);
            Assert.AreEqual(0, (await MineRow()).StoredAmount);
        }

        private async Task ActivateFullCartAsync()
        {
            await using var ctx = Db.CreateDbContext();
            var mission = await ctx.PlayerMission.FirstOrDefaultAsync(m => m.MissionType == MissionType.FullCart);
            if (mission is null)
            {
                var player = await ctx.Player.SingleAsync(p => p.UserId == 7);
                ctx.PlayerMission.Add(new PlayerMissionDTO { PlayerId = player.Id, MissionType = MissionType.FullCart, Status = MissionStatus.Active });
            }
            else mission.Status = MissionStatus.Active;
            await ctx.SaveChangesAsync();
        }
    }
}
