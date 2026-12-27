using Shards.Model.Config;
using Shards.Model.DTO;
using Shards.Model.Rules;

namespace Shards.Service
{
    /// <summary>O que o sorteio de uma oferta decide: minério, elemento (o do minério), defesa e estoque (em unidades do minério).</summary>
    public record DepositRoll(OreType Ore, Element Element, int Defense, int Stock);

    /// <summary>Cria e sorteia as ofertas semanais de depósitos (entidades já rastreadas pelo DbContext, sem acesso a banco).</summary>
    public static class DepositTracker
    {
        /// <summary>Os depósitos só existem para quem investiu ao menos 1 ponto na skill Deposits.</summary>
        public static bool IsUnlocked(int depositsSkillLevel) => depositsSkillLevel >= 1;

        /// <summary>
        /// Cria as ofertas que faltam na semana (slots de 1 a Deposits.Slots). Cada uma sorteia um minério entre os que a skill já libera
        /// (raridade até maxTier). O sorteio é determinístico por (jogador, semana, slot, nº de trocas): duas leituras simultâneas geram
        /// a mesma oferta, e a que perder a corrida cai no índice único.
        /// </summary>
        public static List<DepositDTO> CreateMissing(IReadOnlyCollection<DepositDTO> thisWeek, int playerId, DateOnly week, GameRules rules, DateTime nowUtc, int maxTier)
        {
            List<DepositDTO> created = [];

            for (int slot = 1; slot <= rules.Balance.Deposits.Slots; slot++)
            {
                if (thisWeek.Any(d => d.Slot == slot)) continue;

                DepositRoll roll = Roll(rules, playerId, week, slot, rerollCount: 0, maxTier, exclude: null);

                created.Add(new DepositDTO
                {
                    PlayerId = playerId,
                    Slot = slot,
                    Ore = roll.Ore,
                    WeekStart = week,
                    Element = roll.Element,
                    DefenseMax = roll.Defense,
                    DefenseCurrent = roll.Defense,
                    StockMax = roll.Stock,
                    StockRemaining = roll.Stock,
                    CreatedAt = nowUtc,
                });
            }

            return created;
        }

        /// <summary>
        /// Sorteia uma oferta: o minério (ponderado por Weight, entre os de raridade até maxTier; numa troca, o atual fica de fora quando há
        /// mais de um, para o jogador nunca pagar por uma troca que não muda nada), a defesa (faixa da raridade +- variância) e o estoque
        /// (defesa x PrizePerDefense / valor do minério).
        /// </summary>
        public static DepositRoll Roll(GameRules rules, int playerId, DateOnly week, int slot, int rerollCount, int maxTier, OreType? exclude)
        {
            // semente fixa e inteira (nunca HashCode.Combine/GetHashCode: variam a cada execução)
            var random = new Random(unchecked(playerId * 7919 + week.DayNumber * 104729 + slot * 1299709 + rerollCount * 15485863));

            List<OreOptions> pool = rules.DepositOres(maxTier).ToList();
            if (pool.Count == 0) throw new InvalidOperationException($"Nenhum minério de depósito até a raridade {maxTier}.");
            if (exclude is { } current && pool.Count > 1) pool.RemoveAll(o => o.Ore == current);

            OreOptions ore = PickByWeight(random, pool, o => o.Deposit!.Weight);

            DepositTierOptions tier = rules.FindTier(ore.Deposit!.Tier)
                ?? throw new InvalidOperationException($"Faixa {ore.Deposit.Tier} de depósito não configurada.");

            double factor = 1 + tier.DefenseVariance * (2 * random.NextDouble() - 1);
            int defense = Math.Max(1, (int)Math.Round(tier.Defense * factor, MidpointRounding.AwayFromZero));

            return new DepositRoll(ore.Ore, ore.Element, defense, rules.StockFor(ore.Ore, defense));
        }

        /// <summary>Sorteia um minério da lista, ponderado pelo peso informado.</summary>
        public static OreOptions PickByWeight(Random random, IReadOnlyList<OreOptions> pool, Func<OreOptions, double> weightOf)
        {
            double roll = random.NextDouble() * pool.Sum(weightOf);
            double accumulated = 0;
            foreach (OreOptions candidate in pool)
            {
                accumulated += weightOf(candidate);
                if (roll < accumulated) return candidate;
            }

            return pool[^1];
        }
    }
}
