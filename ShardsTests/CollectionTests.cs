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
    [TestClass]
    public class CollectionTests : ShardsServiceTestBase
    {
        private ShardsMapper Mapper => new(Rules);

        private WorkshopService Workshop => new(Db, Rules, Mapper);

        private DepositService Deposits => new(Db, Rules, Mapper);

        private async Task ChangeAsync(Func<Shards.Repo.ShardsDbctx, PlayerDTO, Task> change)
        {
            await using var ctx = Db.CreateDbContext();
            await change(ctx, await ctx.Player.SingleAsync());
            await ctx.SaveChangesAsync();
        }

        private Task SetSkillAsync(SkillType type, int level) => ChangeAsync((ctx, player) =>
        {
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = type, Level = level });
            return Task.CompletedTask;
        });

        private Task SetProductionAsync(OreType ore) => ChangeAsync(async (ctx, _) => (await ctx.Mine.SingleAsync()).ProductionType = ore);

        /// <summary>Libera os depósitos e deixa o do slot 1 com o minério, a defesa e o estoque dados.</summary>
        private async Task<int> SeedDepositAsync(OreType ore, int defense, DepositStatus status)
        {
            await SetSkillAsync(SkillType.Deposits, 3);
            int id = (await Players.GetStateAsync(7)).Deposits!.Items.Single(i => i.Slot == 1).Id;
            await ChangeAsync(async (ctx, _) =>
            {
                DepositDTO deposit = await ctx.Deposit.SingleAsync(d => d.Id == id);
                deposit.Ore = ore;
                deposit.Element = Rules.ElementOf(ore);
                deposit.Status = status;
                deposit.DefenseMax = 100;
                deposit.DefenseCurrent = defense;
                deposit.StockMax = deposit.StockRemaining = 100;
            });
            return id;
        }

        private CollectionService Collection => new(Db, Rules, Mapper);

        private async Task<List<CollectionCardRes>> CollectionAsync() => (await Players.GetStateAsync(7)).Collection;

        private async Task<CollectionStageRes> StageAsync(OreType ore, ItemStage stage) =>
            (await CollectionAsync()).Single(c => c.OreType == ore).Stages.Single(s => s.Stage == stage);

        /// <summary>Atalho de teste: grava a carta direto, sem passar pela ação que a desbloqueia.</summary>
        private Task GiveCardAsync(OreType ore, ItemStage stage = ItemStage.Raw) => ChangeAsync((ctx, player) =>
        {
            ctx.CollectionCard.Add(new CollectionCardDTO { PlayerId = player.Id, OreType = ore, Stage = stage, ObtainedAtUtc = Rules.UtcNow });
            return Task.CompletedTask;
        });

        private static async Task AssertFailsAsync(ShardsErrorCode code, Func<Task> action) =>
            Assert.AreEqual(code, (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code);

        /// <summary>Os itens obtidos, como "Ruby/Raw", na ordem da resposta.</summary>
        private async Task<string[]> ObtainedAsync() =>
            (await CollectionAsync()).SelectMany(e => e.Stages.Where(s => s.Obtained).Select(s => $"{e.OreType}/{s.Stage}")).ToArray();

        private async Task<int> QuantityInRowAsync(OreType ore, ItemStage stage)
        {
            await using var ctx = Db.CreateDbContext();
            return (await ctx.InventoryItem.SingleAsync(i => i.OreType == ore && i.Stage == stage)).Quantity;
        }

        [TestMethod]
        public async Task NewPlayer_SeesEveryCard_WithNothingObtained()
        {
            var collection = await CollectionAsync();

            CollectionAssert.AreEqual(
                Balance.Ores.Where(o => o.Kind != OreKind.Currency).Select(o => o.Ore).ToArray(),
                collection.Select(e => e.OreType).ToArray(), "na ordem do catálogo");
            foreach (var entry in collection)
                CollectionAssert.AreEqual(new[] { ItemStage.Raw, ItemStage.Polished, ItemStage.Faceted }, entry.Stages.Select(s => s.Stage).ToArray());
            Assert.IsFalse(collection.SelectMany(e => e.Stages).Any(s => s.Obtained));
        }

        [TestMethod]
        public async Task Quartz_NeverHasACard_EvenWithBalance()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 10);
            await Mines.CollectCartAsync(7, 1);

            Assert.IsTrue(await InventoryOf(OreType.Quartz) > 0);
            Assert.IsFalse((await CollectionAsync()).Any(e => e.OreType == OreType.Quartz));
            Assert.AreEqual(0, (await ObtainedAsync()).Length);
        }

        [TestMethod]
        public async Task Mining_UnlocksOnlyWhenTheOreIsCollected()
        {
            await SeedPlayerAsync();
            await SetProductionAsync(OreType.Ruby);
            Random.Value = 0.0; // primeiro item da tabela: o rubi

            await Mines.MineAsync(7, 1, 10);
            Assert.AreEqual(0, (await ObtainedAsync()).Length, "no vagonete ainda não conta");

            await Mines.CollectCartAsync(7, 1);
            CollectionAssert.AreEqual(new[] { "Ruby/Raw" }, await ObtainedAsync());
        }

        [TestMethod]
        public async Task ExtractingADeposit_UnlocksTheRawCard()
        {
            await SeedPlayerAsync();
            int id = await SeedDepositAsync(OreType.Amethyst, defense: 0, DepositStatus.Open);

            await Deposits.MineAsync(7, id, 5);

            CollectionAssert.AreEqual(new[] { "Amethyst/Raw" }, await ObtainedAsync());
        }

        [TestMethod]
        public async Task CraftingUnlocksEachStage_AndSpendingEverythingKeepsTheCards()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Workshop, 2);
            await GiveOresAsync(OreType.Quartz, 10_000);
            await GiveOresAsync(OreType.Ruby, 15);
            await GiveCardAsync(OreType.Ruby);

            await Workshop.CraftAsync(7, "Ruby", "Polished", 3);
            CollectionAssert.AreEqual(new[] { "Ruby/Raw", "Ruby/Polished" }, await ObtainedAsync());

            await Workshop.CraftAsync(7, "Ruby", "Faceted", 1);
            string[] all = ["Ruby/Raw", "Ruby/Polished", "Ruby/Faceted"];
            CollectionAssert.AreEqual(all, await ObtainedAsync());

            int id = await SeedDepositAsync(OreType.Ruby, defense: 100, DepositStatus.Sealed);
            await Deposits.AttackAsync(7, id, new AttackDepositReq { Attackers = [new() { Ore = "Ruby", Stage = "Faceted", Quantity = 1 }] });

            foreach (ItemStage stage in Enum.GetValues<ItemStage>())
                Assert.AreEqual(0, await QuantityInRowAsync(OreType.Ruby, stage), $"{stage}: gastou tudo");
            CollectionAssert.AreEqual(all, await ObtainedAsync());

            await ChangeAsync(async (ctx, _) => ctx.InventoryItem.RemoveRange(await ctx.InventoryItem.ToListAsync()));
            CollectionAssert.AreEqual(all, await ObtainedAsync(), "a coleção não depende das linhas do inventário");
        }

        [TestMethod]
        public async Task OreThatCannotBeCut_HasOnlyTheRawStage()
        {
            Balance.Ores.Single(o => o.Ore == OreType.Amethyst).Craftable = false;

            var collection = await CollectionAsync();

            Assert.AreEqual(ItemStage.Raw, collection.Single(e => e.OreType == OreType.Amethyst).Stages.Single().Stage);
            Assert.AreEqual(3, collection.Single(e => e.OreType == OreType.Ruby).Stages.Count);
        }

        [TestMethod]
        public async Task Rarity_IsTheDepositTier_AndNullForQuartz()
        {
            var ores = (await Players.GetStateAsync(7)).Ores;

            foreach (var ore in Balance.Ores)
                Assert.AreEqual(ore.Deposit?.Tier, ores.Single(o => o.OreType == ore.Ore).Rarity, $"{ore.Ore}");
            Assert.IsNull(ores.Single(o => o.OreType == OreType.Quartz).Rarity);
            Assert.AreEqual(3, ores.Single(o => o.OreType == OreType.Amethyst).Rarity);
        }

        // ---- registro

        [TestMethod]
        public async Task TheDateIsTheFirstTime_AndObtainingAgainCreatesNothing()
        {
            await SeedPlayerAsync();
            int id = await SeedDepositAsync(OreType.Amethyst, defense: 0, DepositStatus.Open);

            await Deposits.MineAsync(7, id, 1);
            Time.Advance(TimeSpan.FromHours(1));
            await Deposits.MineAsync(7, id, 1);

            await using var ctx = Db.CreateDbContext();
            Assert.AreEqual(Start, (await ctx.CollectionCard.SingleAsync()).ObtainedAtUtc);
            Assert.AreEqual(Start, (await StageAsync(OreType.Amethyst, ItemStage.Raw)).ObtainedAtUtc);
        }

        [TestMethod]
        public async Task HavingItInTheInventory_IsNotEnough_WhoDeliversDecidesIfItCounts()
        {
            await SeedPlayerAsync();
            await GiveOresAsync(OreType.Ruby, 10); // direto no banco, sem CollectionTracker

            Assert.AreEqual(0, (await ObtainedAsync()).Length);
        }

        [TestMethod]
        public async Task ChangingProductionAndUpgradingTheCart_AlsoCollect_AndUnlock()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.CartCapacity, 1);
            await GiveOresAsync(OreType.Quartz, 10_000);
            Random.Value = 0.0;

            await SetProductionAsync(OreType.Ruby);
            await Mines.MineAsync(7, 1, 1);
            await Mines.SetProductionAsync(7, 1, "Sapphire");
            CollectionAssert.AreEqual(new[] { "Ruby/Raw" }, await ObtainedAsync());

            await Mines.MineAsync(7, 1, 1);
            await Mines.UpgradeCartAsync(7, 1);
            CollectionAssert.AreEqual(new[] { "Ruby/Raw", "Sapphire/Raw" }, await ObtainedAsync());
        }

        [TestMethod]
        public async Task ActionThatFails_UnlocksNothing()
        {
            await SeedPlayerAsync();
            await SetProductionAsync(OreType.Ruby);
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 1);

            // esvazia o vagonete, mas não tem quartzo para a troca: nada é gravado
            await AssertFailsAsync(ShardsErrorCode.NotEnoughResources, () => Mines.SetProductionAsync(7, 1, "Emerald"));

            Assert.AreEqual(0, (await ObtainedAsync()).Length);
        }

        // ---- carta vista

        [TestMethod]
        public async Task Seen_CoversOnlyWhatWasObtained_AndALaterStageIsNewAgain()
        {
            await SeedPlayerAsync();
            await GiveCardAsync(OreType.Ruby);
            await GiveCardAsync(OreType.Sapphire);
            Assert.IsFalse((await StageAsync(OreType.Ruby, ItemStage.Raw)).Seen);

            var res = await Collection.MarkSeenAsync(7, "ruby");

            Assert.IsTrue(res.Single(c => c.OreType == OreType.Ruby).Stages[0].Seen);
            Assert.IsFalse((await StageAsync(OreType.Sapphire, ItemStage.Raw)).Seen, "só a carta aberta");

            await GiveCardAsync(OreType.Ruby, ItemStage.Polished);
            Assert.IsTrue((await StageAsync(OreType.Ruby, ItemStage.Raw)).Seen);
            Assert.IsFalse((await StageAsync(OreType.Ruby, ItemStage.Polished)).Seen);
        }

        // ---- recompensas

        [TestMethod]
        public async Task Claim_PaysTheStageReward_Once()
        {
            await SeedPlayerAsync();
            await GiveCardAsync(OreType.Ruby, ItemStage.Faceted);
            var reward = Rules.CollectionRewardOf(ItemStage.Faceted);

            var res = await Collection.ClaimAsync(7, "Ruby", "Faceted");

            Assert.AreEqual(reward.Xp, res.Rewards.Xp);
            Assert.AreEqual(reward.Quartz, res.Rewards.Ores.Single().Quantity);
            Assert.IsTrue(res.LevelUp);
            Assert.AreEqual(res.Player.Level, (await PlayerRow()).SkillPoints, "cada nível dá um ponto");
            Assert.AreEqual(reward.Quartz, await InventoryOf(OreType.Quartz));
            Assert.IsTrue(res.Collection.Single(c => c.OreType == OreType.Ruby).Stages.Single(s => s.Stage == ItemStage.Faceted).Claimed);

            await AssertFailsAsync(ShardsErrorCode.CardAlreadyClaimed, () => Collection.ClaimAsync(7, "Ruby", "Faceted"));
            Assert.AreEqual(reward.Quartz, await InventoryOf(OreType.Quartz));
        }

        [TestMethod]
        public async Task Claim_AndSeen_RejectWhatWasNotObtainedOrDoesNotExist()
        {
            await SeedPlayerAsync();
            await GiveCardAsync(OreType.Ruby);

            await AssertFailsAsync(ShardsErrorCode.CardNotObtained, () => Collection.ClaimAsync(7, "Ruby", "Polished"));
            await AssertFailsAsync(ShardsErrorCode.CardNotObtained, () => Collection.MarkSeenAsync(7, "Sapphire"));
            foreach (string? bad in new[] { null, "", "4", "Nope", "Quartz" })
            {
                await AssertFailsAsync(ShardsErrorCode.InvalidCard, () => Collection.ClaimAsync(7, bad, "Raw"));
                await AssertFailsAsync(ShardsErrorCode.InvalidCard, () => Collection.MarkSeenAsync(7, bad));
            }
            await AssertFailsAsync(ShardsErrorCode.InvalidCard, () => Collection.ClaimAsync(7, "Ruby", "0"));
            await AssertFailsAsync(ShardsErrorCode.PlayerNotFound, () => Collection.ClaimAsync(99, "Ruby", "Raw"));

            Balance.Ores.Single(o => o.Ore == OreType.Ruby).Craftable = false;
            await AssertFailsAsync(ShardsErrorCode.InvalidCard, () => Collection.ClaimAsync(7, "Ruby", "Polished"));
        }

        [TestMethod]
        public void Validator_RequiresOneRewardPerStage_AndNoNegatives()
        {
            var validator = new GameBalanceOptionsValidator();
            Balance.Collection.Stages.RemoveAll(s => s.Stage == ItemStage.Faceted);
            Balance.Collection.Stages[0].Quartz = -1;

            string failures = string.Join("; ", validator.Validate(null, Balance).Failures!);

            StringAssert.Contains(failures, "exatamente uma recompensa para Faceted");
            StringAssert.Contains(failures, "valores negativos");
        }

        [TestMethod]
        public async Task State_SerializesTheContractTheFrontExpects()
        {
            await SeedPlayerAsync();
            await GiveCardAsync(OreType.Ruby);

            string json = JsonSerializer.Serialize(await Players.GetStateAsync(7), new JsonSerializerOptions(JsonSerializerDefaults.Web));

            StringAssert.Contains(json, "\"collection\":[{\"oreType\":\"Ruby\",\"stages\":[{\"stage\":\"Raw\",\"obtained\":true,\"obtainedAtUtc\":\"2026-10-06T12:00:00Z\",\"seen\":false,\"claimed\":false,\"reward\":{\"xp\":10,");
            StringAssert.Contains(json, "\"rarity\":null");
        }
    }
}
