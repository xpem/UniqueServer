using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Errors;

namespace ShardsTests
{
    /// <summary>Nome da mina: grátis, opcional e sem efeito no resto dela.</summary>
    [TestClass]
    public class RenameMineTests : ShardsServiceTestBase
    {
        private async Task<string?> NameInStateAsync(int uid = 7) => (await Players.GetStateAsync(uid)).Mines.Single().Name;

        [TestMethod]
        public async Task NewMine_HasNoName()
        {
            await SeedPlayerAsync();

            Assert.IsNull(await NameInStateAsync());
        }

        [TestMethod]
        public async Task Rename_SavesAndReturnsTheNormalizedName()
        {
            await SeedPlayerAsync();

            var res = await Mines.RenameAsync(7, 1, "  Toca   do Rubi ");

            Assert.AreEqual("Toca do Rubi", res.Mine.Name);
            Assert.AreEqual(1, res.Mine.MineNumber);
            Assert.AreEqual("Toca do Rubi", await NameInStateAsync());
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        public async Task EmptyName_GoesBackToTheDefault(string? empty)
        {
            await SeedPlayerAsync();
            await Mines.RenameAsync(7, 1, "Toca");

            var res = await Mines.RenameAsync(7, 1, empty);

            Assert.IsNull(res.Mine.Name);
            Assert.IsNull(await NameInStateAsync());
        }

        [TestMethod]
        public async Task MaxLength_CountsAfterNormalizing()
        {
            await SeedPlayerAsync();
            string longest = new('a', MineDTO.NameMaxLength);

            Assert.AreEqual(longest, (await Mines.RenameAsync(7, 1, $"  {longest}  ")).Mine.Name);
        }

        [TestMethod]
        [DataRow("aaaaaaaaaaaaaaaaaaaaa")] // 21
        [DataRow("Toca\ndo Rubi")]
        [DataRow("Toca\tdo Rubi")]
        public async Task InvalidName_KeepsTheCurrentOne(string invalid)
        {
            await SeedPlayerAsync();
            await Mines.RenameAsync(7, 1, "Antiga");

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.RenameAsync(7, 1, invalid));

            Assert.AreEqual(ShardsErrorCode.InvalidMineName, ex.Code);
            Assert.AreEqual("Antiga", await NameInStateAsync());
        }

        [TestMethod]
        public async Task MineThePlayerDoesNotOwn_IsMineNotFound()
        {
            await SeedPlayerAsync();

            var ex = await Assert.ThrowsExactlyAsync<ShardsException>(() => Mines.RenameAsync(7, 2, "Toca"));

            Assert.AreEqual(ShardsErrorCode.MineNotFound, ex.Code);
        }

        [TestMethod]
        public async Task SameMineNumberOfAnotherPlayer_IsNotTouched()
        {
            await SeedPlayerAsync(7);
            await SeedPlayerAsync(8);

            await Mines.RenameAsync(7, 1, "Toca");

            Assert.IsNull(await NameInStateAsync(8));
        }

        [TestMethod]
        public async Task Rename_KeepsTheCart_AndTheOtherActionsKeepTheName()
        {
            await SeedPlayerAsync();
            Random.Value = 0.0;
            await Mines.MineAsync(7, 1, 10);

            Assert.AreEqual(10, (await Mines.RenameAsync(7, 1, "Toca")).Mine.CartAmount);

            Assert.AreEqual("Toca", (await Mines.CollectCartAsync(7, 1)).Cart.Name);

            await GiveOresAsync(OreType.Quartz, 100_000);
            Assert.AreEqual("Toca", (await Mines.SetProductionAsync(7, 1, "Sapphire")).Mine.Name);

            await using (var ctx = Db.CreateDbContext())
            {
                int playerId = (await ctx.Player.SingleAsync(p => p.UserId == 7)).Id;
                var skill = await ctx.PlayerSkill.FirstOrDefaultAsync(s => s.PlayerId == playerId && s.SkillType == SkillType.CartCapacity);
                if (skill is null) ctx.PlayerSkill.Add(new PlayerSkillDTO { PlayerId = playerId, SkillType = SkillType.CartCapacity, Level = 1 });
                else skill.Level = 1;
                await ctx.SaveChangesAsync();
            }

            Assert.AreEqual("Toca", (await Mines.UpgradeCartAsync(7, 1)).Mine.Name);
        }
    }
}
