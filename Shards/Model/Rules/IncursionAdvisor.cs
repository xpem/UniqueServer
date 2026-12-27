using Shards.Model.Config;
using Shards.Model.DTO;

namespace Shards.Model.Rules
{
    /// <summary>Uma carga para o golem. Vazia (quartzo 0) quando não dá para vencer nem a primeira câmara.</summary>
    public record IncursionLoad(int Quartz, IReadOnlyList<GemStack> Attackers, IReadOnlyList<GemStack> Defenders)
    {
        public static readonly IncursionLoad Empty = new(0, [], []);
    }

    /// <summary>
    /// Sugere a carga do golem com o que o jogador tem: vencer o máximo de câmaras, depois gastar menos e, no empate, poupar as gemas raras.
    /// É uma heurística: monta a carga gema a gema e confere cada passo com o próprio IncursionCombat, então o que ela devolve sempre
    /// funciona no envio. Depois troca as gemas caras por mais gemas baratas, enquanto couber. Repete com pesos diferentes para o espaço
    /// (capacidade apertada) e para o quartzo (jogador com pouco).
    /// </summary>
    public static class IncursionAdvisor
    {
        // pesos de busca, não balanceamento: quanto "custa", em quartzo, ocupar um espaço, e quanto pesa o quartzo do contra-ataque
        private static readonly double[] SlotPrices = [0, 1500, 10000];
        private static readonly double[] QuartzWeights = [1, 20];

        // desempate: abaixo de 1 quartzo por gema na prática, só decide entre cargas de mesmo custo
        private const double RarityPenalty = 0.01;

        private sealed record Kind(OreType Ore, ItemStage Stage, int Stock, double Price);

        public static IncursionLoad Suggest(
            GameRules rules,
            IncursionRouteOptions route,
            IEnumerable<IncursionChamberDTO> chambers,
            int quartz,
            IReadOnlyList<GemStack> gems,
            int capacity,
            int gemAttackLevel)
        {
            List<IncursionChamberDTO> all = chambers.OrderBy(c => c.Number).ToList();
            List<Kind> kinds = gems.Where(g => g.Quantity > 0)
                .Select(g => new Kind(g.Ore, g.Stage, g.Quantity, PriceOf(rules, g.Ore, g.Stage)))
                .OrderBy(k => k.Price).ThenBy(k => k.Ore).ThenBy(k => k.Stage)
                .ToList();

            for (int target = all.Count; target >= 1; target--)
            {
                if (quartz < (long)target * route.FuelPerChamber) continue;

                List<IncursionChamberDTO> goal = all.Take(target).ToList();
                IncursionLoad? best = null;
                double bestCost = double.MaxValue;

                foreach (double weight in QuartzWeights)
                {
                    foreach (double slotPrice in SlotPrices)
                    {
                        // o golem usa as gemas empatadas na ordem da lista: testa as polidas primeiro e as facetadas primeiro
                        foreach (bool strongFirst in new[] { false, true })
                        {
                            IncursionLoad? load = new Builder(rules, route, goal, kinds, capacity, gemAttackLevel, weight, strongFirst).Build(slotPrice);
                            if (load is null || load.Quartz > quartz) continue;

                            double cost = load.Quartz + GemCost(rules, load.Attackers) + GemCost(rules, load.Defenders);
                            if (cost < bestCost) (best, bestCost) = (load, cost);
                        }
                    }

                    // pesar mais o quartzo só serve a quem não tem o bastante para a carga mais barata
                    if (best is not null) return best;
                }
            }

            return IncursionLoad.Empty;
        }

        private static double GemCost(GameRules rules, IEnumerable<GemStack> gems) => gems.Sum(g => g.Quantity * PriceOf(rules, g.Ore, g.Stage));

        /// <summary>Quanto vale uma gema, em quartzo de lapidação, com um acréscimo mínimo para as que não saem das minas.</summary>
        private static double PriceOf(GameRules rules, OreType ore, ItemStage stage)
        {
            double price = 0;
            foreach (WorkshopStepOptions step in rules.Balance.Workshop.Where(s => s.Stage <= stage).OrderBy(s => s.Stage))
                price = price * step.InputQuantity + step.Cost.Where(c => c.Ore == OreType.Quartz).Sum(c => c.Quantity);

            OreOptions? entry = rules.FindOre(ore);
            return price + (entry?.Kind == OreKind.Gem ? 0 : RarityPenalty * (rules.IncursionDrawOf(ore)?.Tier ?? 1));
        }

        /// <summary>
        /// Monta uma carga que vence todas as câmaras da meta. Aqui o quartzo não tem limite: quem chama compara o gasto com o que o
        /// jogador tem.
        /// </summary>
        private sealed class Builder(
            GameRules rules, IncursionRouteOptions route, List<IncursionChamberDTO> goal, List<Kind> kinds,
            int capacity, int gemAttackLevel, double quartzWeight, bool strongFirst)
        {
            private readonly int _maxStacks = rules.Balance.Incursions.MaxStacks;

            private sealed record Plan(List<GemStack> Attackers, List<GemStack> Defenders, IncursionOutcome Outcome, double Cost);

            /// <summary>Nulo se não couber ou faltar gema.</summary>
            public IncursionLoad? Build(double slotPrice)
            {
                Plan? plan = Complete([], slotPrice);
                if (plan is null) return null;

                // troca uma gema cara por gemas baratas enquanto a carga inteira couber e ficar mais barata
                while (true)
                {
                    Plan current = plan;
                    double cheapest = kinds[0].Price;
                    Plan? better = kinds
                        .Where(k => k.Price > cheapest && QuantityIn(current.Attackers, k) > 0)
                        .SelectMany(k => SlotPrices.Take(2).Select(price => Complete(WithoutUnit(current.Attackers, k), price)))
                        .Where(p => p is not null && p.Cost < current.Cost)
                        .MinBy(p => p!.Cost);

                    if (better is null) break;
                    plan = better;
                }

                // só vai o que é gasto; a ordem das listas não muda, então o resultado do envio é o mesmo
                return new IncursionLoad(plan.Outcome.QuartzUsed, Used(plan.Attackers, plan.Outcome.AttackersLeft), Used(plan.Defenders, plan.Outcome.DefendersLeft));
            }

            private IncursionOutcome Run(List<GemStack> attackers, List<GemStack> defenders) =>
                IncursionCombat.Resolve(rules, route, goal, int.MaxValue, attackers, defenders, gemAttackLevel);

            private bool CanAdd(Kind kind, List<GemStack> list, List<GemStack> other) =>
                kind.Stock > QuantityIn(list, kind) + QuantityIn(other, kind)
                && (list.Count < _maxStacks || QuantityIn(list, kind) > 0);

            /// <summary>Completa o ataque até vencer a meta e preenche a defesa que compensa; nulo se não der.</summary>
            private Plan? Complete(List<GemStack> attackers, double slotPrice)
            {
                List<GemStack> defenders = [];

                // ataque: enquanto alguma câmara não cai, acrescenta a gema de melhor preço por dano útil contra ela
                IncursionOutcome outcome = Run(attackers, defenders);
                while (outcome.ChambersCleared < goal.Count)
                {
                    if (attackers.Sum(g => g.Quantity) >= capacity) return null;

                    IncursionChamberDTO failed = goal[outcome.ChambersCleared];
                    Element element = rules.ElementOf(failed.Ore);
                    double missing = failed.Defense - outcome.AttackersLeft.Sum(g => g.Quantity * DepositCombat.DamagePerUnit(rules, g, element, gemAttackLevel));

                    Kind? pick = kinds
                        .Where(k => CanAdd(k, attackers, defenders))
                        .Select(k => (Kind: k, Damage: Math.Min(missing, DepositCombat.DamagePerUnit(rules, new GemStack(k.Ore, k.Stage, 1), element, gemAttackLevel))))
                        .Where(x => x.Damage > 0)
                        .OrderBy(x => (x.Kind.Price + slotPrice) / x.Damage)
                        .Select(x => x.Kind)
                        .FirstOrDefault();
                    if (pick is null) return null;

                    AddUnit(attackers, pick);
                    attackers.Sort((a, b) => strongFirst ? b.Stage.CompareTo(a.Stage) : a.Stage.CompareTo(b.Stage));
                    outcome = Run(attackers, defenders);
                }

                // tira o que não foi gasto e refaz a conta, para as sobras do resultado baterem com a lista
                attackers = Used(attackers, outcome.AttackersLeft);
                outcome = Run(attackers, defenders);

                // defesa: nos espaços que sobraram, uma gema por vez, só enquanto ela sair mais barata que o quartzo que economiza
                int free = capacity - attackers.Sum(g => g.Quantity);
                for (; free > 0; free--)
                {
                    double bestGain = 0;
                    List<GemStack>? bestDefenders = null;
                    IncursionOutcome? bestOutcome = null;

                    foreach (Kind kind in kinds.Where(k => rules.DefenseOf(k.Ore, k.Stage) > 0 && CanAdd(k, defenders, attackers)))
                    {
                        List<GemStack> trial = [.. defenders];
                        AddUnit(trial, kind);
                        IncursionOutcome result = Run(attackers, trial);

                        double gain = (outcome.QuartzUsed - result.QuartzUsed) * quartzWeight - kind.Price;
                        if (gain > bestGain) (bestGain, bestDefenders, bestOutcome) = (gain, trial, result);
                    }

                    if (bestDefenders is null) break;
                    defenders = bestDefenders;
                    outcome = bestOutcome!;
                }

                return new Plan(attackers, defenders, outcome, outcome.QuartzUsed * quartzWeight + GemCost(rules, attackers) + GemCost(rules, defenders));
            }
        }

        private static int QuantityIn(IEnumerable<GemStack> stacks, Kind kind) =>
            stacks.Where(g => g.Ore == kind.Ore && g.Stage == kind.Stage).Sum(g => g.Quantity);

        private static void AddUnit(List<GemStack> stacks, Kind kind)
        {
            int index = stacks.FindIndex(g => g.Ore == kind.Ore && g.Stage == kind.Stage);
            if (index >= 0) stacks[index] = stacks[index] with { Quantity = stacks[index].Quantity + 1 };
            else stacks.Add(new GemStack(kind.Ore, kind.Stage, 1));
        }

        private static List<GemStack> WithoutUnit(IEnumerable<GemStack> stacks, Kind kind) => stacks
            .Select(g => g.Ore == kind.Ore && g.Stage == kind.Stage ? g with { Quantity = g.Quantity - 1 } : g)
            .Where(g => g.Quantity > 0)
            .ToList();

        private static List<GemStack> Used(IEnumerable<GemStack> loaded, IReadOnlyList<GemStack> left) => loaded
            .Select(g => g with { Quantity = g.Quantity - left.Where(l => l.Ore == g.Ore && l.Stage == g.Stage).Sum(l => l.Quantity) })
            .Where(g => g.Quantity > 0)
            .ToList();
    }
}
