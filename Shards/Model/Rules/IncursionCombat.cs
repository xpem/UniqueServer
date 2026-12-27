using Shards.Model.Config;
using Shards.Model.DTO;

namespace Shards.Model.Rules
{
    /// <summary>O que acontece numa câmara. Se o golem não entra (Cleared falso), nada é gasto.</summary>
    public record ChamberOutcome(
        IncursionChamberDTO Chamber,
        bool Cleared,
        int Fuel,
        int CounterFuel,
        IReadOnlyList<GemStack> AttackersUsed,
        IReadOnlyList<GemStack> DefendersUsed);

    /// <summary>O resultado de uma incursão inteira, com uma entrada por câmara da rota e o que sobra da carga.</summary>
    public record IncursionOutcome(
        IReadOnlyList<ChamberOutcome> Chambers,
        int ChambersCleared,
        IncursionEndReason EndReason,
        int QuartzLeft,
        IReadOnlyList<GemStack> AttackersLeft,
        IReadOnlyList<GemStack> DefendersLeft)
    {
        public int QuartzUsed => Chambers.Sum(c => c.Fuel + c.CounterFuel);
    }

    /// <summary>
    /// Regras puras da incursão do golem (sem banco, sem sorteio): percorre as câmaras com a carga dada. O combate é o do depósito
    /// (DepositCombat), mas o contra-ataque não absorvido custa quartzo. Tudo é determinístico, então a prévia é exata.
    /// </summary>
    public static class IncursionCombat
    {
        /// <summary>
        /// Em cada câmara o golem usa primeiro as gemas de ataque com maior multiplicador contra o chacra dela e as de defesa que sofrem o
        /// menor (no empate, a ordem da lista): sem isso, a gema levada para a câmara 3 seria gasta na 1. Ele só entra na câmara que
        /// consegue vencer, com ataque para zerar a defesa e quartzo para o custo fixo mais o contra-ataque; senão, a incursão termina ali.
        /// </summary>
        public static IncursionOutcome Resolve(
            GameRules rules,
            IncursionRouteOptions route,
            IEnumerable<IncursionChamberDTO> chambers,
            int quartz,
            IReadOnlyList<GemStack> attackers,
            IReadOnlyList<GemStack> defenders,
            int gemAttackLevel = 0)
        {
            List<GemStack> attackersLeft = [.. attackers];
            List<GemStack> defendersLeft = [.. defenders];
            List<ChamberOutcome> results = [];
            IncursionEndReason end = IncursionEndReason.Cleared;

            foreach (IncursionChamberDTO chamber in chambers.OrderBy(c => c.Number))
            {
                if (end != IncursionEndReason.Cleared)
                {
                    results.Add(NotEntered(chamber));
                    continue;
                }

                Element element = rules.ElementOf(chamber.Ore);

                StrikeResult strike = DepositCombat.Strike(
                    rules, element, chamber.Defense,
                    attackersLeft.OrderByDescending(g => rules.ElementMultiplier(rules.ElementOf(g.Ore), element)),
                    gemAttackLevel);

                if (strike.Dealt < chamber.Defense)
                {
                    end = IncursionEndReason.OutOfAttack;
                    results.Add(NotEntered(chamber));
                    continue;
                }

                AbsorbResult absorb = DepositCombat.Absorb(
                    rules, element, strike.Dealt * route.CounterRatio,
                    defendersLeft.OrderBy(g => rules.ElementMultiplier(element, rules.ElementOf(g.Ore))));

                int counterFuel = DepositCombat.CostOf(absorb.Unabsorbed, rules.Balance.Incursions.QuartzPerCounterPoint);

                if (quartz < (long)route.FuelPerChamber + counterFuel)
                {
                    end = IncursionEndReason.OutOfFuel;
                    results.Add(NotEntered(chamber));
                    continue;
                }

                quartz -= route.FuelPerChamber + counterFuel;
                Spend(attackersLeft, strike.Used);
                Spend(defendersLeft, absorb.Used);
                results.Add(new ChamberOutcome(chamber, true, route.FuelPerChamber, counterFuel, strike.Used, absorb.Used));
            }

            return new IncursionOutcome(results, results.Count(r => r.Cleared), end, quartz, attackersLeft, defendersLeft);
        }

        private static ChamberOutcome NotEntered(IncursionChamberDTO chamber) => new(chamber, false, 0, 0, [], []);

        private static void Spend(List<GemStack> stacks, IReadOnlyList<GemStack> used)
        {
            foreach (GemStack item in used)
            {
                int index = stacks.FindIndex(g => g.Ore == item.Ore && g.Stage == item.Stage);
                int left = stacks[index].Quantity - item.Quantity;
                if (left > 0) stacks[index] = stacks[index] with { Quantity = left };
                else stacks.RemoveAt(index);
            }
        }
    }
}
