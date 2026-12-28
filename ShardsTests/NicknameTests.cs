using Microsoft.Extensions.Options;
using Moq;
using Shards.Model.Config;
using Shards.Model.Errors;
using Shards.Model.Rules;
using Shards.Service;

namespace ShardsTests
{
    /// <summary>O apelido, visto por outros jogadores: único, limitado e opcional.</summary>
    [TestClass]
    public class NicknameTests : ShardsServiceTestBase
    {
        private readonly NicknameOptions _options = new();

        private NicknameService Nicknames => new(Db, new ShardsMapper(Rules), Mock.Of<IOptionsMonitor<NicknameOptions>>(o => o.CurrentValue == _options));

        private static async Task<ShardsErrorCode> CodeOf(Func<Task> action) => (await Assert.ThrowsExactlyAsync<ShardsException>(action)).Code;

        [TestMethod]
        public async Task NewPlayers_HaveAnAutomaticName_AndDifferentCodes()
        {
            var a = (await Players.GetStateAsync(7)).Player;
            var b = (await Players.GetStateAsync(8)).Player;

            Assert.IsNull(a.Nickname);
            StringAssert.Matches(a.Name, new("^Mineiro [0-9A-F]{4}$"));
            Assert.AreEqual(a.Name[8..], a.PublicId.ToString()[..4].ToUpperInvariant());
            Assert.AreNotEqual(Guid.Empty, a.PublicId);
            Assert.AreNotEqual(a.PublicId, b.PublicId);
        }

        [TestMethod]
        public async Task Set_SavesTheNormalizedNickname_AndEmptyGoesBack()
        {
            await SeedPlayerAsync();

            var res = await Nicknames.SetAsync(7, "  Toca   do Rubi ");
            Assert.AreEqual("Toca do Rubi", res.Player.Name);
            Assert.AreEqual("Toca do Rubi", (await Players.GetStateAsync(7)).Player.Nickname);

            foreach (string? empty in new[] { null, "", "   " })
            {
                await Nicknames.SetAsync(7, "Toca");
                res = await Nicknames.SetAsync(7, empty);
                Assert.IsNull(res.Player.Nickname);
                StringAssert.StartsWith(res.Player.Name, "Mineiro ");
            }
        }

        [TestMethod]
        public async Task Taken_IgnoresCase_ButNotForTheOwner()
        {
            await SeedPlayerAsync(7);
            await SeedPlayerAsync(8);
            await Nicknames.SetAsync(7, "Rubí");

            Assert.AreEqual(ShardsErrorCode.NicknameTaken, await CodeOf(() => Nicknames.SetAsync(8, "RUBÍ")));
            Assert.AreEqual("RUBÍ", (await Nicknames.SetAsync(7, "RUBÍ")).Player.Name);

            await Nicknames.SetAsync(7, null);
            Assert.AreEqual("rubí", (await Nicknames.SetAsync(8, "rubí")).Player.Name, "liberado quando o dono o apaga");
        }

        [TestMethod]
        public async Task BlockedTerms_ComeFromTheConfiguration()
        {
            await SeedPlayerAsync();
            _options.BlockedTerms.Add("feio");

            Assert.AreEqual(ShardsErrorCode.InvalidNickname, await CodeOf(() => Nicknames.SetAsync(7, "Golem Feio")));
        }

        [TestMethod]
        [DataRow("abc")]
        [DataRow("aaaaaaaaaaaaaaaaaaaa")] // 20
        [DataRow("João d'Água-9")]
        [DataRow("Mineirinho")]
        [DataRow("Rei Mineiro")]
        public void Valid(string name) => Assert.AreEqual(name, NicknameRules.Parse(name, []));

        [TestMethod]
        [DataRow("ab")]
        [DataRow("aaaaaaaaaaaaaaaaaaaaa")] // 21
        [DataRow("---")]
        [DataRow("Rubi 💎")]
        [DataRow("Toca\ndo Rubi")]
        [DataRow("Toca_do_Rubi")]
        [DataRow("Rubi\u200Bx")] // espaço de largura zero
        [DataRow("\u0410na")] // "А" cirílico
        [DataRow("Mineiro 4F2A")]
        [DataRow("MINEIRO")]
        [DataRow("mineiro-1")]
        [DataRow("-Mineiro 1")]
        public void Invalid(string name) =>
            Assert.AreEqual(ShardsErrorCode.InvalidNickname, Assert.ThrowsExactly<ShardsException>(() => NicknameRules.Parse(name, [])).Code);

        [TestMethod]
        public void LoneSurrogate_IsInvalid_NotACrash() =>
            Assert.AreEqual(ShardsErrorCode.InvalidNickname, Assert.ThrowsExactly<ShardsException>(() => NicknameRules.Parse("abc\uD800", [])).Code);

        [TestMethod]
        public void DecomposedAccents_CountAsOneLetter() => Assert.AreEqual("José", NicknameRules.Parse("Jose\u0301", []));

        [TestMethod]
        [DataRow("Feio", true)]
        [DataRow("o féio", true)]
        [DataRow("f-e-i-o", true)]
        [DataRow("Feioso", false)] // termo curto: só palavra inteira
        [DataRow("SuperHorrível", true)] // termo longo: em qualquer parte
        [DataRow("horri vel", true)]
        public void BlockedTerms(string name, bool blocked)
        {
            string[] terms = ["feio", "Horrivel", ""];

            if (blocked) Assert.ThrowsExactly<ShardsException>(() => NicknameRules.Parse(name, terms));
            else Assert.AreEqual(name, NicknameRules.Parse(name, terms));
        }
    }
}
