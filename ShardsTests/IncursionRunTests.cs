using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Res;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>O golem em ação: envio, andamento, volta antecipada e coleta. A rota 1 é fixada em 3 câmaras de rubi, para as contas serem previsíveis.</summary>
    [TestClass]
    public class IncursionRunTests : ShardsServiceTestBase
    {
        // por câmara: 5 rubis polidos (4 de ataque cada) derrubam 20 de defesa; o contra-ataque custa 1 ponto x 20 quartzos
        private const int Fuel = 70, Counter = 20, GemsPerChamber = 5, Reward = 100, ChamberMinutes = 460;

        private IncursionService Incursions => new(Db, Rules, new ShardsMapper(Rules));

        private async Task ChangeAsync(Action<Shards.Repo.ShardsDbctx, PlayerDTO> change)
        {
            await using var ctx = Db.CreateDbContext();
            change(ctx, await ctx.Player.SingleAsync(p => p.UserId == 7));
            await ctx.SaveChangesAsync();
        }

        /// <summary>Cria o jogador com a skill, a rota 1 fixada, 1000 quartzos e 20 rubis polidos. Devolve os ids das 3 rotas.</summary>
        private async Task<int[]> SeedAsync(int level = 3)
        {
            await SeedPlayerAsync();
            await ChangeAsync((ctx, p) =>
            {
                ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = p.Id, SkillType = SkillType.Incursions, Level = level });
                ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = p.Id, OreType = OreType.Quartz, Quantity = 1000 });
                ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = p.Id, OreType = OreType.Ruby, Stage = ItemStage.Polished, Quantity = 20 });
            });

            int[] ids = (await StateAsync()).Items.Select(i => i.Id).ToArray();

            await using var db = Db.CreateDbContext();
            foreach (var chamber in await db.Set<IncursionChamberDTO>().Where(c => c.IncursionId == ids[0]).ToListAsync())
                (chamber.Ore, chamber.Defense, chamber.Reward) = (OreType.Ruby, 20, Reward);
            await db.SaveChangesAsync();
            return ids;
        }

        private async Task<IncursionsStateRes> StateAsync() => (await Players.GetStateAsync(7)).Incursions!;

        private async Task<IncursionRes> RouteAsync(int id) => (await StateAsync()).Items.Single(i => i.Id == id);

        private async Task<int> StockAsync(OreType ore, ItemStage stage = ItemStage.Raw)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.InventoryItem.Where(i => i.OreType == ore && i.Stage == stage).SumAsync(i => i.Quantity);
        }

        private static SendIncursionReq Load(int quartz, int rubies, bool preview = false) =>
            new() { Quartz = quartz, Attackers = [new GemStackReq { Ore = "Ruby", Stage = "Polished", Quantity = rubies }], Preview = preview };

        private static async Task<ShardsErrorCode> CodeOf(Func<Task> action) => (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code;

        private void AdvanceMinutes(double minutes) => Time.Advance(TimeSpan.FromMinutes(minutes));

        [TestMethod]
        public async Task Send_TakesTheWholeLoad_AndMatchesThePreview()
        {
            int id = (await SeedAsync())[0];

            var preview = await Incursions.SendAsync(7, id, Load(500, 18, preview: true));
            Assert.AreEqual(1000, await StockAsync(OreType.Quartz), "a prévia não grava");

            var sent = await Incursions.SendAsync(7, id, Load(500, 18));

            Assert.IsFalse(sent.Preview);
            Assert.IsTrue(sent.CanConfirm);
            Assert.AreEqual(3, sent.ChambersCleared);
            Assert.AreEqual(500 - 3 * (Fuel + Counter), sent.Leftovers.Quartz);
            Assert.AreEqual(18 - 3 * GemsPerChamber, sent.Leftovers.Gems.Single().Quantity);
            Assert.AreEqual(JsonSerializer.Serialize(preview.Chambers), JsonSerializer.Serialize(sent.Chambers));
            Assert.AreEqual(500, await StockAsync(OreType.Quartz));
            Assert.AreEqual(2, await StockAsync(OreType.Ruby, ItemStage.Polished));
            Assert.AreEqual(id, sent.Incursions.ActiveId);
            Assert.AreEqual(IncursionStatus.Running, sent.Incursions.Items.Single(i => i.Id == id).Status);
        }

        [TestMethod]
        public async Task Running_AdvancesWithTheClock_WithoutWriting()
        {
            int id = (await SeedAsync())[0];
            await Incursions.SendAsync(7, id, Load(500, 18));

            AdvanceMinutes(ChamberMinutes);
            var route = await RouteAsync(id);

            Assert.AreEqual(IncursionStatus.Running, route.Status);
            Assert.IsNull(route.EndReason, "só aparece no fim");
            Assert.AreEqual(Start, route.SentAtUtc);
            Assert.AreEqual(Start.AddHours(23), route.EndsAtUtc);
            CollectionAssert.AreEqual(new[] { true, false, false }, route.Chambers.Select(c => c.Cleared).ToArray());
            CollectionAssert.AreEqual(new[] { ChamberMinutes, 2 * ChamberMinutes, 3 * ChamberMinutes }, route.Chambers.Select(c => (int)(c.EndsAtUtc!.Value - Start).TotalMinutes).ToArray());
            Assert.IsTrue((await StateAsync()).Items.All(i => !i.CanSend), "o golem está ocupado");

            AdvanceMinutes(2 * ChamberMinutes);
            route = await RouteAsync(id);
            Assert.AreEqual(IncursionStatus.Finished, route.Status);
            Assert.AreEqual(IncursionEndReason.Cleared, route.EndReason);
            Assert.IsTrue(route.Chambers.All(c => c.Cleared));
        }

        [TestMethod]
        public async Task Collect_DeliversTheRewards_TheXpAndTheLeftovers_Once()
        {
            int id = (await SeedAsync())[0];
            int xpBefore = (await Players.GetStateAsync(7)).Player.Experience;
            await Incursions.SendAsync(7, id, Load(500, 18));

            AdvanceMinutes(3 * ChamberMinutes - 1);
            Assert.AreEqual(ShardsErrorCode.IncursionNotFinished, await CodeOf(() => Incursions.CollectAsync(7, id)));

            AdvanceMinutes(1);
            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual(OreType.Ruby, res.Rewards.Single().OreType);
            Assert.AreEqual(3 * Reward, res.Rewards.Single().Quantity);
            Assert.AreEqual(230, res.Leftovers.Quartz);
            Assert.AreEqual(3, res.Leftovers.Gems.Single().Quantity);
            Assert.AreEqual(15, res.XpGained);
            Assert.AreEqual(xpBefore + 15, res.Player.Experience);
            Assert.AreEqual(IncursionEndReason.Cleared, res.EndReason);
            Assert.IsNull(res.Incursions.ActiveId);
            Assert.AreEqual(IncursionStatus.Collected, res.Incursions.Items.Single(i => i.Id == id).Status);

            Assert.AreEqual(1000 - 270, await StockAsync(OreType.Quartz));
            Assert.AreEqual(3 * Reward, await StockAsync(OreType.Ruby));
            Assert.AreEqual(5, await StockAsync(OreType.Ruby, ItemStage.Polished));

            Assert.AreEqual(ShardsErrorCode.IncursionNotRunning, await CodeOf(() => Incursions.CollectAsync(7, id)));
            Assert.AreEqual(3 * Reward, await StockAsync(OreType.Ruby));
            Assert.AreEqual(ShardsErrorCode.IncursionAlreadyDone, await CodeOf(() => Incursions.SendAsync(7, id, Load(100, 5))));
            Assert.AreEqual(ShardsErrorCode.IncursionAlreadyDone, await CodeOf(() => Incursions.SuggestAsync(7, id)));
        }

        [TestMethod]
        public async Task Collect_UnlocksOnlyTheRawCards_OfTheClearedChambers()
        {
            int id = (await SeedAsync())[0];
            await using (var db = Db.CreateDbContext())
            {
                var last = await db.Set<IncursionChamberDTO>().SingleAsync(c => c.IncursionId == id && c.Number == 3);
                (last.Ore, last.Defense) = (OreType.Sapphire, 9999);
                await db.SaveChangesAsync();
            }

            var sent = await Incursions.SendAsync(7, id, Load(500, 18));
            Assert.AreEqual(IncursionEndReason.OutOfAttack, sent.EndReason);
            Assert.AreEqual(Start.AddMinutes(2 * ChamberMinutes), sent.EndsAtUtc, "termina na última câmara vencida");
            Assert.IsNull((await RouteAsync(id)).Chambers[2].EndsAtUtc);

            AdvanceMinutes(2 * ChamberMinutes);
            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual(2, res.ChambersCleared);
            Assert.AreEqual(8, res.Leftovers.Gems.Single().Quantity, "nada é gasto na câmara que ele não vence");
            await using var ctx = Db.CreateDbContext();
            var cards = await ctx.CollectionCard.ToListAsync();
            Assert.AreEqual((OreType.Ruby, ItemStage.Raw), (cards.Single().OreType, cards.Single().Stage), "nem a safira nem o rubi polido que sobrou");
        }

        [TestMethod]
        public async Task OutOfFuel_CollectsWhatWasCleared()
        {
            int id = (await SeedAsync())[0];
            await Incursions.SendAsync(7, id, Load(Fuel + Counter + Fuel + Counter - 1, 18));
            AdvanceMinutes(ChamberMinutes);

            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual(IncursionEndReason.OutOfFuel, res.EndReason);
            Assert.AreEqual(1, res.ChambersCleared);
            Assert.AreEqual(Fuel + Counter - 1, res.Leftovers.Quartz);
            Assert.AreEqual(Reward, res.Rewards.Single().Quantity);
        }

        [TestMethod]
        public async Task Recall_KeepsTheClearedChambers_AndLosesOnlyTheFuelOfTheCurrentOne()
        {
            int id = (await SeedAsync())[0];
            await Incursions.SendAsync(7, id, Load(500, 18));
            AdvanceMinutes(ChamberMinutes + 10);

            var recalled = (await Incursions.RecallAsync(7, id)).Incursions;
            var route = recalled.Items.Single(i => i.Id == id);
            Assert.AreEqual(IncursionStatus.Finished, route.Status);
            Assert.AreEqual(IncursionEndReason.Recalled, route.EndReason);
            Assert.AreEqual(id, recalled.ActiveId, "o golem só fica livre depois da coleta");

            AdvanceMinutes(10 * ChamberMinutes);
            CollectionAssert.AreEqual(new[] { true, false, false }, (await RouteAsync(id)).Chambers.Select(c => c.Cleared).ToArray(), "o relógio não vence mais câmaras");

            var res = await Incursions.CollectAsync(7, id);
            Assert.AreEqual(Reward, res.Rewards.Single().Quantity);
            Assert.AreEqual(500 - (Fuel + Counter) - Fuel, res.Leftovers.Quartz);
            Assert.AreEqual(18 - GemsPerChamber, res.Leftovers.Gems.Single().Quantity);
            Assert.AreEqual(5, res.XpGained);
        }

        [TestMethod]
        public async Task Recall_InTheFirstChamber_ReturnsAllButItsFuel()
        {
            int id = (await SeedAsync())[0];
            await Incursions.SendAsync(7, id, Load(500, 18));
            await Incursions.RecallAsync(7, id);

            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual(0, res.Rewards.Count);
            Assert.AreEqual(0, res.XpGained);
            Assert.AreEqual(1000 - Fuel, await StockAsync(OreType.Quartz));
            Assert.AreEqual(20, await StockAsync(OreType.Ruby, ItemStage.Polished));
        }

        [TestMethod]
        public async Task Recall_OutsideARun_IsRejected_AndKeepsThePrize()
        {
            int id = (await SeedAsync())[0];
            Assert.AreEqual(ShardsErrorCode.IncursionNotRunning, await CodeOf(() => Incursions.RecallAsync(7, id)), "não enviada");
            Assert.AreEqual(ShardsErrorCode.IncursionNotRunning, await CodeOf(() => Incursions.CollectAsync(7, id)));

            await Incursions.SendAsync(7, id, Load(500, 18));
            AdvanceMinutes(3 * ChamberMinutes);
            Assert.AreEqual(ShardsErrorCode.IncursionNotRunning, await CodeOf(() => Incursions.RecallAsync(7, id)), "já terminou");
            Assert.AreEqual(3, (await Incursions.CollectAsync(7, id)).ChambersCleared);
            Assert.AreEqual(ShardsErrorCode.IncursionNotRunning, await CodeOf(() => Incursions.RecallAsync(7, id)), "já coletada");
            Assert.AreEqual(ShardsErrorCode.IncursionNotFound, await CodeOf(() => Incursions.RecallAsync(7, 99999)));
            Assert.AreEqual(ShardsErrorCode.IncursionNotFound, await CodeOf(() => Incursions.CollectAsync(7, 99999)));
        }

        /// <summary>A carga e o gasto que a tela mostra fecham com as sobras da coleta, em qualquer fim.</summary>
        [TestMethod]
        [DataRow(18, 500, false)]
        [DataRow(18, Fuel + Counter + Fuel + Counter - 1, false, DisplayName = "sem quartzo para a segunda")]
        [DataRow(18, 500, true, DisplayName = "chamado de volta na segunda")]
        public async Task Load_MinusTheSpendingOfTheChambers_MatchesTheLeftovers(int rubies, int quartz, bool recall)
        {
            int id = (await SeedAsync())[0];
            Assert.IsNull((await RouteAsync(id)).Load);

            await Incursions.SendAsync(7, id, Load(quartz, rubies));
            if (recall)
            {
                AdvanceMinutes(ChamberMinutes + 1);
                await Incursions.RecallAsync(7, id);
            }
            else AdvanceMinutes(3 * ChamberMinutes);

            IncursionRes route = await RouteAsync(id);
            Assert.AreEqual(quartz, route.Load!.Quartz);
            Assert.AreEqual((OreType.Ruby, rubies), (route.Load.Gems.Single().OreType, route.Load.Gems.Single().Quantity));

            var left = (await Incursions.CollectAsync(7, id)).Leftovers;
            Assert.AreEqual(left.Quartz, quartz - route.Chambers.Sum(c => c.Fuel + c.CounterFuel));
            Assert.AreEqual(left.Gems.Sum(g => g.Quantity), rubies - route.Chambers.Sum(c => c.GemsUsed.Sum(g => g.Quantity)));

            var after = await RouteAsync(id);
            Assert.AreEqual(quartz, after.Load!.Quartz, "a rota feita continua mostrando a carga");
        }

        [TestMethod]
        public async Task GolemIsBusy_UntilTheCollection()
        {
            int[] ids = await SeedAsync();
            await Incursions.SendAsync(7, ids[0], Load(500, 18));

            Assert.AreEqual("GolemBusy", (await Incursions.SendAsync(7, ids[1], Load(300, 2, preview: true))).Blocker, "a prévia de outra rota continua funcionando");
            Assert.AreEqual(ShardsErrorCode.GolemBusy, await CodeOf(() => Incursions.SendAsync(7, ids[1], Load(300, 2))));

            AdvanceMinutes(3 * ChamberMinutes);
            Assert.AreEqual(ShardsErrorCode.GolemBusy, await CodeOf(() => Incursions.SendAsync(7, ids[1], Load(300, 2))), "à espera da coleta");
            Assert.AreEqual(500, await StockAsync(OreType.Quartz), "nada foi gasto");

            await Incursions.CollectAsync(7, ids[0]);
            Assert.IsTrue((await RouteAsync(ids[1])).CanSend);
        }

        [TestMethod]
        public async Task RealSend_ThrowsTheBlocker_AndSpendsNothing()
        {
            int id = (await SeedAsync())[0];

            Assert.AreEqual(ShardsErrorCode.GolemOverloaded, await CodeOf(() => Incursions.SendAsync(7, id, Load(500, 21))));
            Assert.AreEqual(ShardsErrorCode.NotEnoughResources, await CodeOf(() => Incursions.SendAsync(7, id, Load(1001, 18))));
            Assert.AreEqual(ShardsErrorCode.InvalidSupplies, await CodeOf(() => Incursions.SendAsync(7, id, Load(500, 1))));

            Assert.AreEqual(1000, await StockAsync(OreType.Quartz));
            Assert.AreEqual(IncursionStatus.Available, (await RouteAsync(id)).Status);
        }

        [TestMethod]
        public async Task CrossingTheWeek_KeepsTheRun_AndNewRoutesAppear()
        {
            int id = (await SeedAsync())[0];
            Time.Now = new DateTimeOffset(Rules.NextWeekResetUtc).AddMinutes(-10);
            int current = (await StateAsync()).Items.Single(i => i.Route == 1).Id;
            Assert.AreEqual(id, current);
            await Incursions.SendAsync(7, id, Load(500, 18));

            AdvanceMinutes(20);
            var state = await StateAsync();
            Assert.AreEqual(4, state.Items.Count, "as 3 da semana nova e a que está com o golem");
            Assert.AreEqual(id, state.ActiveId);
            Assert.AreEqual(IncursionStatus.Running, state.Items.Single(i => i.Id == id).Status);
            Assert.AreEqual(4, (await StateAsync()).Items.Count, "não cria as rotas de novo");

            Time.Advance(TimeSpan.FromDays(15));
            Assert.AreEqual(3, (await Incursions.CollectAsync(7, id)).ChambersCleared);
            Assert.AreEqual(3, (await StateAsync()).Items.Count);
        }

        [TestMethod]
        public async Task ConfigurationChanges_DoNotTouchARunInProgress()
        {
            int id = (await SeedAsync())[0];
            await Incursions.SendAsync(7, id, Load(500, 18));

            var route = Balance.Incursions.Routes[0];
            (route.FuelPerChamber, route.ChamberMinutes, route.XpPerChamber, route.CounterRatio) = (999, 999, 999, 1);
            AdvanceMinutes(3 * ChamberMinutes);
            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual((3, 230, 15), (res.ChambersCleared, res.Leftovers.Quartz, res.XpGained));
        }

        [TestMethod]
        [DataRow(MissionType.IncursionTraining, "Incursions", 22, SkillType.Deposits)]
        [DataRow(MissionType.GolemCapacityTraining, "GolemCapacity", 24, SkillType.Incursions)]
        public async Task SkillMissions_CompleteOnTheirOwnSkill(MissionType mission, string skill, int level, SkillType required)
        {
            await SeedPlayerAsync();
            await SeedChainAsync(mission);
            await ChangeAsync((ctx, p) =>
            {
                (p.Level, p.SkillPoints) = (level, 2);
                ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = p.Id, SkillType = required, Level = 1 });
            });

            Assert.AreEqual(0, (await Skills.DistributeAsync(7, "DoubleDrop")).Missions.Count);
            Assert.AreEqual((mission, MissionStatus.Completed), OnlyMission((await Skills.DistributeAsync(7, skill)).Missions));
        }

        private static (MissionType, MissionStatus) OnlyMission(List<MissionRes> missions) => (missions.Single().Type, missions.Single().Status);

        [TestMethod]
        public async Task FirstIncursion_CompletesOnTheRealSendOnly()
        {
            int id = (await SeedAsync())[0];
            await SeedChainAsync(MissionType.FirstIncursion);

            Assert.AreEqual(0, (await Incursions.SendAsync(7, id, Load(500, 18, preview: true))).Missions.Count);
            Assert.AreEqual(MissionStatus.Active, (await Players.GetStateAsync(7)).Missions.Single(m => m.Type == MissionType.FirstIncursion).Status);

            Assert.AreEqual((MissionType.FirstIncursion, MissionStatus.Completed), OnlyMission((await Incursions.SendAsync(7, id, Load(500, 18))).Missions));
        }

        [TestMethod]
        [DataRow(18, false, true)]
        [DataRow(6, false, false, DisplayName = "vencer só parte da rota não conta")]
        [DataRow(18, true, false, DisplayName = "chamar de volta não conta")]
        public async Task RouteCleared_CompletesOnCollectingAClearedRoute(int rubies, bool recall, bool completes)
        {
            int id = (await SeedAsync())[0];
            await SeedChainAsync(MissionType.RouteCleared);

            Assert.AreEqual(0, (await Incursions.SendAsync(7, id, Load(500, rubies))).Missions.Count, "enviar ainda não basta");
            if (recall) await Incursions.RecallAsync(7, id);
            AdvanceMinutes(3 * ChamberMinutes);
            Assert.AreEqual(MissionStatus.Active, (await Players.GetStateAsync(7)).Missions.Single(m => m.Type == MissionType.RouteCleared).Status, "falta coletar");

            var res = await Incursions.CollectAsync(7, id);

            if (completes) Assert.AreEqual((MissionType.RouteCleared, MissionStatus.Completed), OnlyMission(res.Missions));
            else Assert.AreEqual(0, res.Missions.Count);
        }

        /// <summary>Quem já passou deste ponto da cadeia recebe as quatro, já concluídas, sem perder nem repetir a missão em que está.</summary>
        [TestMethod]
        public async Task PlayersPastThatPoint_ReceiveTheFourMissionsCompleted_AndKeepTheirCurrentOne()
        {
            int id = (await SeedAsync())[0];
            await ChangeAsync((ctx, p) => ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = p.Id, SkillType = SkillType.GolemCapacity, Level = 1 }));
            await Incursions.SendAsync(7, id, Load(500, 18));
            AdvanceMinutes(3 * ChamberMinutes);
            await Incursions.CollectAsync(7, id);
            await SeedChainAsync(MissionType.MaxExploreTraining, MissionStatus.Claimed);
            await ChangeAsync((ctx, p) => ctx.PlayerMission.Add(new PlayerMissionDTO { PlayerId = p.Id, MissionType = MissionType.AncestralBrew, Status = MissionStatus.Active }));

            MissionType[] four = [MissionType.IncursionTraining, MissionType.FirstIncursion, MissionType.RouteCleared, MissionType.GolemCapacityTraining];
            foreach (MissionType mission in four)
            {
                var visible = (await Players.GetStateAsync(7)).Missions.ToDictionary(m => m.Type, m => m.Status);
                Assert.AreEqual(2, visible.Count, $"{mission} e o Elixir");
                Assert.AreEqual(MissionStatus.Completed, visible[mission]);
                Assert.AreEqual(MissionStatus.Active, visible[MissionType.AncestralBrew]);
                await Missions.ClaimAsync(7, mission.ToString());
            }

            Assert.AreEqual(MissionType.AncestralBrew, (await Players.GetStateAsync(7)).Missions.Single().Type);
        }

        [TestMethod]
        public async Task Leftovers_OfTheSameGemInBothLists_ComeBackTogether()
        {
            int id = (await SeedAsync())[0];
            var req = Load(210, 15);
            req.Defenders = [new GemStackReq { Ore = "Ruby", Stage = "Polished", Quantity = 5 }];
            var sent = await Incursions.SendAsync(7, id, req);
            int used = sent.Chambers.Sum(c => c.AttackersUsed.Concat(c.DefendersUsed).Sum(g => g.Quantity));
            AdvanceMinutes(3 * ChamberMinutes);

            var res = await Incursions.CollectAsync(7, id);

            Assert.AreEqual(3, res.ChambersCleared);
            Assert.AreEqual(18, used, "15 no ataque e 1 na defesa de cada câmara");
            Assert.AreEqual(2, res.Leftovers.Gems.Single().Quantity);
            Assert.AreEqual(2, await StockAsync(OreType.Ruby, ItemStage.Polished));
        }
    }
}
