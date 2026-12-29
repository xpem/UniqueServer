using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Errors;
using Shards.Model.Rules;
using Shards.Repo;

namespace Shards.Service
{
    /// <summary>O que uma mineração com energia rendeu. Quem chama decide para onde os drops vão.</summary>
    public record DigResult(SortedDictionary<OreType, int> Drops, int DoubleDrops, int XpGained, bool LevelUp);

    /// <summary>A mineração com energia, igual em toda mina: debita a energia, sorteia os drops e dá XP ao jogador.</summary>
    public static class ActiveMining
    {
        /// <summary>Minera times vezes. NotEnoughEnergy se a energia não cobre todas (nada é alterado nesse caso).</summary>
        public static async Task<DigResult> DigAsync(ShardsDbctx ctx, GameRules rules, PlayerDTO player, ProductionOptions production, int times)
        {
            // energia: regenera e debita; o resto parcial do relógio é preservado
            EnergyState energy = rules.RegenerateMainEnergy(player);
            int cost = times * rules.Balance.Energy.CostPerMine;
            if (energy.Energy < cost) throw new ShardsException(ShardsErrorCode.NotEnoughEnergy);

            player.Energy = energy.Energy - cost;
            player.LastEnergyUpdateUtc = energy.LastUpdateUtc;

            // drops: 1 sorteio por mineração; a skill DoubleDrop pode render um minério extra no mesmo custo
            int doubleDropLevel = await ShardsQueries.GetSkillLevelAsync(ctx, player.Id, SkillType.DoubleDrop);
            SortedDictionary<OreType, int> drops = [];
            int doubleDrops = 0, xpGained = 0;

            for (int i = 0; i < times; i++)
            {
                DropOptions drop = rules.RollDrop(production);
                int quantity = 1;

                if (rules.RollDoubleDrop(doubleDropLevel))
                {
                    quantity = 2;
                    doubleDrops++;
                }

                drops[drop.Ore] = drops.GetValueOrDefault(drop.Ore) + quantity;
                xpGained += drop.Xp;
            }

            // experiência: cada nível ganho dá 1 ponto de habilidade
            XpResult xp = rules.AddExperience(player.Level, player.Experience, xpGained);
            player.Level = xp.Level;
            player.Experience = xp.Experience;
            player.SkillPoints += xp.LevelsGained;
            player.UpdatedAt = rules.UtcNow;

            return new DigResult(drops, doubleDrops, xpGained, xp.LevelsGained > 0);
        }
    }
}
