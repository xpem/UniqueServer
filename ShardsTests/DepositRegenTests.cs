using Microsoft.EntityFrameworkCore;
using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Req;
using Shards.Model.Rules;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>Regeneração da defesa derrubada: 5% por dia, até 20%, com o primeiro passo depois de 24 h.</summary>
    [TestClass]
    public class DepositRegenTests : ShardsServiceTestBase
    {
        private DepositService Deposits => new(Db, Rules, new ShardsMapper(Rules));

        private static DepositDTO Make(int max = 100, int current = 0, DepositStatus status = DepositStatus.Open, DateTime? from = null) => new()
        {
            PlayerId = 1, Slot = 1, Ore = OreType.Ruby, WeekStart = new DateOnly(2026, 10, 3), Element = Element.Fire, DefenseMax = max,
            DefenseCurrent = current, StockMax = 100, StockRemaining = 100, Status = status, CreatedAt = Start, DefenseRegenFromUtc = from,
        };

        /// <summary>Deixa o slot 1 aberto, com defesa máxima 100 já derrubada agora, e gemas para atacar de novo.</summary>
        private async Task<int> SeedBrokenAsync()
        {
            await SeedPlayerAsync(7);
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == 7);
            ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = player.Id, SkillType = SkillType.Deposits, Level = 3 });
            ctx.InventoryItem.Add(new InventoryItemDTO { PlayerId = player.Id, OreType = OreType.Ruby, Stage = ItemStage.Polished, Quantity = 100 });
            await ctx.SaveChangesAsync();

            int id = (await Players.GetStateAsync(7)).Deposits!.Items.Single(i => i.Slot == 1).Id;
            var deposit = await ctx.Deposit.SingleAsync(d => d.Id == id);
            deposit.Ore = OreType.Ruby;
            deposit.Element = Element.Fire;
            deposit.DefenseMax = deposit.DefenseCurrent = 100;
            await ctx.SaveChangesAsync();

            Assert.IsTrue((await AttackAsync(id, 25)).Broken);
            return id;
        }

        // rubi polido contra fogo: 4 de dano por gema
        private Task<Shards.Model.Res.AttackDepositRes> AttackAsync(int id, int rubies, bool preview = false) =>
            Deposits.AttackAsync(7, id, new AttackDepositReq { Attackers = [new GemStackReq { Ore = "Ruby", Stage = "Polished", Quantity = rubies }], Preview = preview });

        private async Task<DepositDTO> LoadAsync(int id)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.Deposit.AsNoTracking().SingleAsync(d => d.Id == id);
        }

        [TestMethod]
        [DataRow(23, 0)]
        [DataRow(24, 5)]
        [DataRow(47, 5)]
        [DataRow(48, 10)]
        [DataRow(96, 20)]
        [DataRow(2400, 20)]
        public void CurrentDefense_RegeneratesInDailySteps_UpToTheCap(int hours, int expected)
        {
            var deposit = Make(from: Start);
            Time.Advance(TimeSpan.FromHours(hours));

            Assert.AreEqual(expected, Rules.CurrentDefense(deposit));
            Assert.AreEqual(0, deposit.DefenseCurrent, "é só cálculo: a entidade não muda");
        }

        [TestMethod]
        public void CurrentDefense_NeverBrokenOrDepleted_DoesNotRegenerate()
        {
            Time.Advance(TimeSpan.FromDays(10));

            Assert.AreEqual(60, Rules.CurrentDefense(Make(current: 60)));
            Assert.AreEqual(0, Rules.CurrentDefense(Make(status: DepositStatus.Depleted, from: Start)));
            Assert.IsNull(Rules.NextDefenseRegen(Make(current: 60)));
            Assert.IsNull(Rules.NextDefenseRegen(Make(status: DepositStatus.Depleted, from: Start)));
        }

        [TestMethod]
        public void NextDefenseRegen_TellsWhenAndHowMuch_AndStopsAtTheCap()
        {
            var deposit = Make(max: 50, from: Start);

            Assert.AreEqual((Start.AddHours(24), 3), Rules.NextDefenseRegen(deposit)); // 2,5 arredonda para 3
            Time.Advance(TimeSpan.FromHours(30));
            Assert.AreEqual((Start.AddHours(48), 2), Rules.NextDefenseRegen(deposit)); // 5 no total
            Time.Advance(TimeSpan.FromDays(5));
            Assert.AreEqual(10, Rules.CurrentDefense(deposit));
            Assert.IsNull(Rules.NextDefenseRegen(deposit));
        }

        [TestMethod]
        public void NextDefenseRegen_TinyDefense_SkipsTheStepsThatRoundToZero()
        {
            var deposit = Make(max: 4, from: Start); // 0,2 por passo; teto 1

            Assert.AreEqual((Start.AddHours(72), 1), Rules.NextDefenseRegen(deposit));
        }

        [TestMethod]
        public void Regen_CanBeTurnedOff()
        {
            Balance.Deposits.Regen.PercentPerStep = 0;
            var deposit = Make(from: Start);
            Time.Advance(TimeSpan.FromDays(10));

            Assert.AreEqual(0, Rules.CurrentDefense(deposit));
            Assert.IsNull(Rules.NextDefenseRegen(deposit));
        }

        [TestMethod]
        public async Task Broken_CanBeMinedDuringTheGrace_ThenNeedsAnotherAttack()
        {
            int id = await SeedBrokenAsync();
            Assert.AreEqual(Start, (await LoadAsync(id)).DefenseRegenFromUtc);

            Time.Advance(TimeSpan.FromHours(23));
            var mined = await Deposits.MineAsync(7, id, 1);
            Assert.IsTrue(mined.Deposit.CanMine);
            Assert.AreEqual(Start.AddHours(24), mined.Deposit.NextDefenseRegenAtUtc);
            Assert.AreEqual(5, mined.Deposit.NextDefenseRegen);

            Time.Advance(TimeSpan.FromHours(1));
            var item = (await Players.GetStateAsync(7)).Deposits!.Items.Single(i => i.Id == id);
            Assert.AreEqual(5, item.DefenseCurrent);
            Assert.IsFalse(item.CanMine);
            Assert.IsTrue(item.CanAttack);
            Assert.AreEqual(DepositStatus.Open, item.Status);
            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Deposits.MineAsync(7, id, 1));
            Assert.AreEqual(ShardsErrorCode.DepositDefenseActive, ex.Code);

            var again = await AttackAsync(id, 25);
            Assert.AreEqual(5, again.DefenseBefore);
            Assert.AreEqual(2, again.AttackersUsed.Single().Quantity, "só o que regenerou custa gemas");
            Assert.IsTrue(again.Broken);
            Assert.AreEqual(Start.AddHours(48), again.Deposit.NextDefenseRegenAtUtc, "a carência recomeça");
            Assert.AreEqual(1, (await Deposits.MineAsync(7, id, 1)).EnergyCost);
        }

        [TestMethod]
        public async Task PartialAttackAfterBroken_KeepsTheRest_AndRestartsTheClock()
        {
            int id = await SeedBrokenAsync();
            Time.Advance(TimeSpan.FromHours(50));

            var partial = await AttackAsync(id, 1);

            Assert.AreEqual(10, partial.DefenseBefore);
            Assert.AreEqual(6, partial.DefenseAfter);
            var saved = await LoadAsync(id);
            Assert.AreEqual(6, saved.DefenseCurrent);
            Assert.AreEqual(Start.AddHours(50), saved.DefenseRegenFromUtc);
            Time.Advance(TimeSpan.FromHours(24));
            Assert.AreEqual(11, Rules.CurrentDefense(saved));
            Assert.IsTrue(MissionTracker.IsSatisfied(MissionType.VaultOpened, new MissionFacts(Deposits: [saved])), "já foi derrubada uma vez");
        }

        [TestMethod]
        public async Task Preview_UsesTheRegeneratedDefense_AndSavesNothing()
        {
            int id = await SeedBrokenAsync();
            Time.Advance(TimeSpan.FromHours(24));

            var preview = await AttackAsync(id, 25, preview: true);

            Assert.AreEqual(5, preview.DefenseBefore);
            var saved = await LoadAsync(id);
            Assert.AreEqual(0, saved.DefenseCurrent);
            Assert.AreEqual(Start, saved.DefenseRegenFromUtc);
        }

        [TestMethod]
        public async Task PartialAttack_NeverBroken_DoesNotStartTheRegeneration()
        {
            int id = await SeedBrokenAsync();
            await using (var ctx = Db.CreateDbContext())
            {
                var fresh = await ctx.Deposit.SingleAsync(d => d.Id == id);
                fresh.DefenseCurrent = 100;
                fresh.DefenseRegenFromUtc = null;
                await ctx.SaveChangesAsync();
            }

            Assert.AreEqual(80, (await AttackAsync(id, 5)).DefenseAfter);
            Time.Advance(TimeSpan.FromDays(5));

            var saved = await LoadAsync(id);
            Assert.IsNull(saved.DefenseRegenFromUtc);
            Assert.AreEqual(80, Rules.CurrentDefense(saved));
        }

        [TestMethod]
        public void Validator_RejectsInvalidRegen()
        {
            Balance.Deposits.Regen = new DepositRegenOptions { StepHours = 0, PercentPerStep = -0.1, MaxPercent = 1.5 };

            var result = new GameBalanceOptionsValidator().Validate(null, Balance);

            Assert.IsTrue(result.Failed);
            Assert.AreEqual(3, result.Failures!.Count(f => f.Contains("Deposits.Regen")));
        }
    }
}
