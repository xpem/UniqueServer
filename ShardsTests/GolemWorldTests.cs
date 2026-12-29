using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>A lista dos golens dos outros jogadores. O jogador 7 olha; os demais enviam o golem por câmaras de rubi iguais.</summary>
    [TestClass]
    public class GolemWorldTests : ShardsServiceTestBase
    {
        private const int ChamberMinutes = 460;

        private IncursionService Incursions => new(Db, Rules, new ShardsMapper(Rules));

        private GolemWorldService World => new(Db, Rules);

        [TestInitialize]
        public async Task Init() => await SeedAsync(7);

        private async Task SeedAsync(int uid, int level = 3)
        {
            await SeedPlayerAsync(uid);
            await using var ctx = Db.CreateDbContext();
            int id = (await ctx.Player.SingleAsync(p => p.UserId == uid)).Id;
            if (level > 0) ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = id, SkillType = SkillType.Incursions, Level = level });
            ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = id, OreType = OreType.Quartz, Quantity = 9000 });
            ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = id, OreType = OreType.Ruby, Stage = ItemStage.Polished, Quantity = 200 });
            await ctx.SaveChangesAsync();
        }

        /// <summary>Envia o golem com gemas para vencer só as primeiras câmaras pedidas. Devolve o id da incursão.</summary>
        private async Task<int> SendAsync(int uid, int chambers = 3, int route = 1)
        {
            int id = (await Players.GetStateAsync(uid)).Incursions!.Items.Single(i => i.Route == route).Id;
            await using (var db = Db.CreateDbContext())
            {
                foreach (var c in await db.Set<IncursionChamberDTO>().Where(c => c.IncursionId == id).ToListAsync())
                    (c.Ore, c.Defense, c.Reward) = (OreType.Ruby, 20, 100);
                await db.SaveChangesAsync();
            }

            var sent = await Incursions.SendAsync(uid, id, new SendIncursionReq { Quartz = 2000, Attackers = [new GemStackReq { Ore = "Ruby", Stage = "Polished", Quantity = 5 * chambers }] });
            Assert.AreEqual(chambers, sent.ChambersCleared);
            return id;
        }

        private void AdvanceMinutes(double minutes) => Time.Advance(TimeSpan.FromMinutes(minutes));

        private async Task<Guid> CodeOfAsync(int uid) => (await Players.GetStateAsync(uid)).Player.PublicId;

        [TestMethod]
        public async Task Active_ShowsOnlyWhatAlreadyHappened()
        {
            await SeedAsync(8);
            await SendAsync(8);

            var golem = (await World.GetAsync(7)).Active.Single();
            Assert.AreEqual(await CodeOfAsync(8), golem.Player.PublicId);
            Assert.AreEqual(GolemActivity.Incursion, golem.Activity);
            Assert.AreEqual(3, golem.Incursion!.ChamberCount);
            Assert.AreEqual(ChamberMinutes, golem.Incursion.ChamberMinutes);
            Assert.AreEqual(Start, golem.Incursion.SentAtUtc);
            Assert.IsNull(golem.Incursion.ReturnedAtUtc);
            Assert.IsNull(golem.Incursion.RouteCleared);
            Assert.IsEmpty(golem.Incursion.ChambersCleared);

            AdvanceMinutes(ChamberMinutes);
            var chamber = (await World.GetAsync(7)).Active.Single().Incursion!.ChambersCleared.Single();
            Assert.AreEqual((1, OreType.Ruby, 100), (chamber.Number, chamber.OreType, chamber.Quantity));
        }

        [TestMethod]
        public async Task Active_DoesNotRevealWhereTheGolemWillStop()
        {
            await SeedAsync(8);
            await SeedAsync(9);
            await SendAsync(8, chambers: 2);
            await SendAsync(9, chambers: 3);

            foreach (int step in new[] { 0, ChamberMinutes, ChamberMinutes - 1 })
            {
                AdvanceMinutes(step);
                var active = (await World.GetAsync(7)).Active;
                Assert.HasCount(2, active);
                Assert.AreEqual(JsonSerializer.Serialize(active[0].Incursion), JsonSerializer.Serialize(active[1].Incursion));
            }

            AdvanceMinutes(1);
            var world = await World.GetAsync(7);
            Assert.HasCount(1, world.Active);
            Assert.IsFalse(world.Returned.Single().Incursion!.RouteCleared);
            Assert.HasCount(2, world.Returned.Single().Incursion!.ChambersCleared);
        }

        [TestMethod]
        public async Task Returned_StaysAfterTheCollection_UntilTheWindowEnds()
        {
            await SeedAsync(8);
            int id = await SendAsync(8);
            AdvanceMinutes(3 * ChamberMinutes);

            var back = (await World.GetAsync(7)).Returned.Single().Incursion!;
            Assert.IsTrue(back.RouteCleared);
            Assert.AreEqual(Start.AddMinutes(3 * ChamberMinutes), back.ReturnedAtUtc);

            await Incursions.CollectAsync(8, id);
            Assert.HasCount(1, (await World.GetAsync(7)).Returned);

            AdvanceMinutes(48 * 60 - 1);
            Assert.HasCount(1, (await World.GetAsync(7)).Returned);
            AdvanceMinutes(1);
            Assert.IsEmpty((await World.GetAsync(7)).Returned);
        }

        [TestMethod]
        public async Task Recalled_AppearsOnlyIfItClearedSomething()
        {
            await SeedAsync(8);
            await SeedAsync(9);
            int early = await SendAsync(8), late = await SendAsync(9);

            await Incursions.RecallAsync(8, early);
            AdvanceMinutes(ChamberMinutes + 5);
            await Incursions.RecallAsync(9, late);

            var world = await World.GetAsync(7);
            Assert.IsEmpty(world.Active);
            Assert.AreEqual(await CodeOfAsync(9), world.Returned.Single().Player.PublicId);
            Assert.IsFalse(world.Returned.Single().Incursion!.RouteCleared);
        }

        [TestMethod]
        public async Task EachGolem_AppearsOnce()
        {
            await SeedAsync(8);
            for (int route = 1; route <= 2; route++)
            {
                int id = await SendAsync(8, 1, route);
                AdvanceMinutes(705);
                await Incursions.CollectAsync(8, id);
            }

            Assert.AreEqual(2, (await World.GetAsync(7)).Returned.Single().Incursion!.Route, "vale a última volta");

            await SendAsync(8, 1, 3);
            var world = await World.GetAsync(7);
            Assert.HasCount(1, world.Active);
            Assert.IsEmpty(world.Returned);
        }

        [TestMethod]
        public async Task ExcludesTheViewer_AndNeedsTheSkill()
        {
            await SendAsync(7);
            Assert.IsEmpty((await World.GetAsync(7)).Active);

            await SeedAsync(8, level: 0);
            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => World.GetAsync(8));
            Assert.AreEqual(ShardsErrorCode.SkillLocked, ex.Code);
        }

        [TestMethod]
        public async Task RespectsTheLimitAndTheOrder()
        {
            Balance.Incursions.World.MaxItems = 2;
            foreach (int uid in new[] { 8, 9, 10 })
            {
                await SeedAsync(uid);
                await SendAsync(uid);
                AdvanceMinutes(1);
            }

            Guid[] expected = [await CodeOfAsync(10), await CodeOfAsync(9)];
            CollectionAssert.AreEqual(expected, (await World.GetAsync(7)).Active.Select(g => g.Player.PublicId).ToArray());
            AdvanceMinutes(3 * ChamberMinutes);
            CollectionAssert.AreEqual(expected, (await World.GetAsync(7)).Returned.Select(g => g.Player.PublicId).ToArray());
        }

        [TestMethod]
        public async Task ChamberMinutes_ComesFromTheIncursion_NotFromTheCurrentConfig()
        {
            await SeedAsync(8);
            await SendAsync(8);
            Balance.Incursions.Routes.Single(r => r.Route == 1).ChamberMinutes = 5;

            Assert.AreEqual(ChamberMinutes, (await World.GetAsync(7)).Active.Single().Incursion!.ChamberMinutes);
        }

        [TestMethod]
        public async Task TheResponse_HasNoPrivateField()
        {
            await SeedAsync(8);
            await SendAsync(8);

            string json = JsonSerializer.Serialize(await World.GetAsync(7), new JsonSerializerOptions(JsonSerializerDefaults.Web));

            StringAssert.Contains(json, "\"activity\":\"Incursion\"");
            foreach (string name in new[] { "userId", "\"id\"", "playerId", "endsAtUtc", "endReason", "load", "quartz", "gems", "email" })
                Assert.IsFalse(json.Contains(name, StringComparison.OrdinalIgnoreCase), name);
        }
    }
}
