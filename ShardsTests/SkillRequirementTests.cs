using Microsoft.EntityFrameworkCore;
using Shards.Model.DTO;
using Shards.Model.Errors;

namespace ShardsTests
{
    [TestClass]
    public class SkillRequirementTests : ShardsServiceTestBase
    {
        private async Task SetPlayerAsync(int level, int points, int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            var player = await ctx.Player.SingleAsync(p => p.UserId == uid);
            player.Level = level;
            player.SkillPoints = points;
            await ctx.SaveChangesAsync();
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

        private async Task<PlayerDTO> PlayerRowAsync(int uid = 7)
        {
            await using var ctx = Db.CreateDbContext();
            return await ctx.Player.AsNoTracking().SingleAsync(p => p.UserId == uid);
        }

        private async Task<ShardsException> LockedAsync(string skill) =>
            await Assert.ThrowsExactlyAsync<ShardsException>(() => Skills.DistributeAsync(7, skill));

        [TestMethod]
        public void AppSettings_Requirements_MatchTheDecisions()
        {
            int Min(SkillType skill, int level) => Rules.RequirementFor(skill, level)!.MinPlayerLevel;

            Assert.AreEqual(4, Min(SkillType.Workshop, 1));
            Assert.AreEqual(7, Min(SkillType.Workshop, 2));
            Assert.AreEqual(14, Min(SkillType.Deposits, 1));
            Assert.AreEqual(17, Min(SkillType.Deposits, 2));
            Assert.AreEqual(20, Min(SkillType.Deposits, 3));

            Assert.AreEqual(SkillType.Workshop, Rules.RequirementFor(SkillType.Deposits, 1)!.RequiresSkill);
            Assert.AreEqual(1, Rules.RequirementFor(SkillType.Deposits, 1)!.RequiresSkillLevel);
            Assert.AreEqual(2, Rules.RequirementFor(SkillType.Deposits, 3)!.RequiresSkillLevel, "a faixa difícil também exige facetadas (oficina 2)");

            Assert.IsNull(Rules.RequirementFor(SkillType.DoubleDrop, 1), "as skills de renda não têm pré-requisito");
            Assert.IsNull(Rules.RequirementFor(SkillType.MineSlots, 1));
            Assert.IsNull(Rules.RequirementFor(SkillType.CartCapacity, 1));
            Assert.AreEqual(3, Rules.MaxSkillLevel(SkillType.Deposits));

            Assert.AreEqual(14, Min(SkillType.GemAttack, 1));
            Assert.AreEqual(SkillType.Deposits, Rules.RequirementFor(SkillType.GemAttack, 1)!.RequiresSkill);
            Assert.IsNull(Rules.RequirementFor(SkillType.GemAttack, 2), "aberta a skill, só os pontos limitam");

            Assert.AreEqual(10, Min(SkillType.MaxEnergy, 1), "dá XP: não pode vir antes de minas e vagonete");
            Assert.AreEqual(14, Min(SkillType.MaxExploreEnergy, 1));
            Assert.AreEqual(SkillType.Deposits, Rules.RequirementFor(SkillType.MaxExploreEnergy, 1)!.RequiresSkill);
        }

        [TestMethod]
        public async Task Workshop_IsLockedBelowTheRequiredPlayerLevel_ThenOpens()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(level: 3, points: 3);

            var ex = await LockedAsync("Workshop");

            Assert.AreEqual(ShardsErrorCode.SkillLocked, ex.Code);
            StringAssert.Contains(ex.ToResponse().Message, "nível 4");
            Assert.AreEqual(3, (await PlayerRowAsync()).SkillPoints, "o ponto não é gasto");

            await SetPlayerAsync(level: 4, points: 3);
            var res = await Skills.DistributeAsync(7, "Workshop");

            Assert.AreEqual(1, res.Skills.Single(s => s.Type == SkillType.Workshop).Level);
            Assert.AreEqual(2, res.SkillPoints);
        }

        [TestMethod]
        public async Task Workshop_LevelTwoNeedsAHigherPlayerLevel()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(level: 6, points: 3);
            await SetSkillAsync(SkillType.Workshop, 1);

            Assert.AreEqual(ShardsErrorCode.SkillLocked, (await LockedAsync("Workshop")).Code);

            await SetPlayerAsync(level: 7, points: 3);
            var res = await Skills.DistributeAsync(7, "Workshop");
            Assert.AreEqual(2, res.Skills.Single(s => s.Type == SkillType.Workshop).Level);
        }

        [TestMethod]
        public async Task Deposits_NeedTheWorkshopAndThePlayerLevel()
        {
            await SeedPlayerAsync();

            // nível suficiente, mas sem a oficina
            await SetPlayerAsync(level: 20, points: 5);
            var noWorkshop = await LockedAsync("Deposits");
            Assert.AreEqual(ShardsErrorCode.SkillLocked, noWorkshop.Code);
            StringAssert.Contains(noWorkshop.ToResponse().Message, "Workshop");

            // oficina, mas nível insuficiente
            await SetSkillAsync(SkillType.Workshop, 1);
            await SetPlayerAsync(level: 13, points: 5);
            Assert.AreEqual(ShardsErrorCode.SkillLocked, (await LockedAsync("Deposits")).Code);

            // os dois: libera
            await SetPlayerAsync(level: 14, points: 5);
            var res = await Skills.DistributeAsync(7, "Deposits");
            Assert.AreEqual(1, res.Skills.Single(s => s.Type == SkillType.Deposits).Level);
        }

        [TestMethod]
        public async Task Deposits_EachLevelUnlocksARarity_WithItsOwnRequirement()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Workshop, 1);
            await SetSkillAsync(SkillType.Deposits, 1);

            await SetPlayerAsync(level: 16, points: 5);
            Assert.AreEqual(ShardsErrorCode.SkillLocked, (await LockedAsync("Deposits")).Code, "o nível 2 pede nível 17");
            await SetPlayerAsync(level: 17, points: 5);
            await Skills.DistributeAsync(7, "Deposits");

            await SetPlayerAsync(level: 20, points: 5);
            Assert.AreEqual(ShardsErrorCode.SkillLocked, (await LockedAsync("Deposits")).Code, "o nível 3 pede a oficina no nível 2 (facetadas)");

            await SetSkillAsync(SkillType.Workshop, 2);
            var res = await Skills.DistributeAsync(7, "Deposits");
            Assert.AreEqual(3, res.Skills.Single(s => s.Type == SkillType.Deposits).Level);
        }

        [TestMethod]
        public async Task TheRequirementIsCheckedBeforeThePoints()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(level: 1, points: 0);

            var ex = await LockedAsync("Workshop");

            Assert.AreEqual(ShardsErrorCode.SkillLocked, ex.Code, "sem ponto e sem nível: o que trava é o requisito");
        }

        [TestMethod]
        public async Task IncomeSkills_HaveNoRequirement()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(level: 1, points: 3);

            await Skills.DistributeAsync(7, "DoubleDrop");
            await Skills.DistributeAsync(7, "CartCapacity");
            var res = await Skills.DistributeAsync(7, "MineSlots");

            Assert.AreEqual(0, res.SkillPoints);
        }

        [TestMethod]
        public async Task State_ShowsTheNextRequirementOfEachSkill()
        {
            await SeedPlayerAsync();
            await SetPlayerAsync(level: 4, points: 0);

            var skills = (await Players.GetStateAsync(7)).Skills;

            var workshop = skills.Single(s => s.Type == SkillType.Workshop).NextRequirement!;
            Assert.AreEqual(4, workshop.MinPlayerLevel);
            Assert.IsNull(workshop.RequiresSkill);
            Assert.IsTrue(workshop.Met, "nível 4 atende a oficina 1");

            var deposits = skills.Single(s => s.Type == SkillType.Deposits).NextRequirement!;
            Assert.AreEqual(14, deposits.MinPlayerLevel);
            Assert.AreEqual(SkillType.Workshop, deposits.RequiresSkill);
            Assert.AreEqual(1, deposits.RequiresSkillLevel);
            Assert.IsFalse(deposits.Met, "falta nível e oficina");

            Assert.IsNull(skills.Single(s => s.Type == SkillType.DoubleDrop).NextRequirement, "sem pré-requisito");
        }

        [TestMethod]
        public async Task State_TheRequirementDisappearsAtTheMaxLevel()
        {
            await SeedPlayerAsync();
            await SetSkillAsync(SkillType.Workshop, 2);

            var workshop = (await Players.GetStateAsync(7)).Skills.Single(s => s.Type == SkillType.Workshop);

            Assert.AreEqual(2, workshop.Level);
            Assert.IsNull(workshop.NextRequirement);
        }

        [TestMethod]
        public async Task SkillRes_SerializesTheRequirement()
        {
            await SeedPlayerAsync();

            var state = await Players.GetStateAsync(7);
            using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(state, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));

            var deposits = doc.RootElement.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("type").GetString() == "Deposits");
            var requirement = deposits.GetProperty("nextRequirement");
            Assert.AreEqual(14, requirement.GetProperty("minPlayerLevel").GetInt32());
            Assert.AreEqual("Workshop", requirement.GetProperty("requiresSkill").GetString());
            Assert.AreEqual(1, requirement.GetProperty("requiresSkillLevel").GetInt32());
            Assert.IsFalse(requirement.GetProperty("met").GetBoolean());
        }

        // ---------------- missões novas

        [TestMethod]
        public async Task DoubleDropTraining_CompletesOnTheFirstPointInDoubleDrop()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.DoubleDropTraining);
            await SetPlayerAsync(level: 1, points: 2);

            var other = await Skills.DistributeAsync(7, "MineSlots");
            Assert.AreEqual(0, other.Missions.Count, "outra skill não conta");

            var res = await Skills.DistributeAsync(7, "DoubleDrop");

            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.DoubleDropTraining).Status);
        }

        [TestMethod]
        public async Task OpenDeposits_CompletesOnTheFirstPointInDeposits()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.OpenDeposits);
            await SetSkillAsync(SkillType.Workshop, 1);
            await SetPlayerAsync(level: 14, points: 1);

            var res = await Skills.DistributeAsync(7, "Deposits");

            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.OpenDeposits).Status);
        }

        [TestMethod]
        public async Task CartLevel3_CompletesWhenAMineReachesCartLevelThree()
        {
            await SeedPlayerAsync();
            await SeedChainAsync(MissionType.CartLevel3);
            await SetSkillAsync(SkillType.CartCapacity, 3);
            await GiveOresAsync(OreType.Quartz, 2000);
            await using (var ctx = Db.CreateDbContext())
            {
                (await ctx.Mine.SingleAsync()).CartLevel = 2;
                await ctx.SaveChangesAsync();
            }

            var res = await Mines.UpgradeCartAsync(7, 1);

            Assert.AreEqual(MissionStatus.Completed, res.Missions.Single(m => m.Type == MissionType.CartLevel3).Status);
        }

        [TestMethod]
        public void MissionFacts_NewConditions()
        {
            var level3 = new MineDTO { PlayerId = 1, MineNumber = 1, CreatedAt = Start, LastCartCollectionUtc = Start, CartLevel = 3 };
            var level2 = new MineDTO { PlayerId = 1, MineNumber = 2, CreatedAt = Start, LastCartCollectionUtc = Start, CartLevel = 2 };
            PlayerSkillDTO Skill(SkillType type, int level) => new() { PlayerId = 1, SkillType = type, Level = level };

            Assert.IsTrue(Shards.Service.MissionTracker.IsSatisfied(MissionType.CartLevel3, new Shards.Service.MissionFacts(Mines: [level2, level3])));
            Assert.IsFalse(Shards.Service.MissionTracker.IsSatisfied(MissionType.CartLevel3, new Shards.Service.MissionFacts(Mines: [level2])));
            Assert.IsTrue(Shards.Service.MissionTracker.IsSatisfied(MissionType.DoubleDropTraining, new Shards.Service.MissionFacts(Skills: [Skill(SkillType.DoubleDrop, 1)])));
            Assert.IsFalse(Shards.Service.MissionTracker.IsSatisfied(MissionType.DoubleDropTraining, new Shards.Service.MissionFacts(Skills: [Skill(SkillType.MineSlots, 4)])));
            Assert.IsTrue(Shards.Service.MissionTracker.IsSatisfied(MissionType.OpenDeposits, new Shards.Service.MissionFacts(Skills: [Skill(SkillType.Deposits, 1)])));
            Assert.IsFalse(Shards.Service.MissionTracker.IsSatisfied(MissionType.OpenDeposits, new Shards.Service.MissionFacts()));
        }
    }
}
