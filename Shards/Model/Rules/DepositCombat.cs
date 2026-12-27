using Shards.Model.Config;
using Shards.Model.DTO;

namespace Shards.Model.Rules
{
    /// <summary>Uma pilha de gemas lapidadas usada num ataque (minério, estágio e quantidade).</summary>
    public record GemStack(OreType Ore, ItemStage Stage, int Quantity);

    /// <summary>
    /// O resultado de um ataque, calculado sem gravar nada (serve à prévia e ao ataque real).
    /// O contra-ataque e a absorção são em pontos (fracionários por causa dos multiplicadores elementais);
    /// a energia perdida já vem arredondada para cima.
    /// </summary>
    public record AttackOutcome(
        int DefenseBefore,
        int DamageDealt,
        int DefenseAfter,
        IReadOnlyList<GemStack> AttackersUsed,
        double CounterAttack,
        double Absorbed,
        double Unabsorbed,
        IReadOnlyList<GemStack> DefendersUsed,
        int EnergyCost);

    /// <summary>O dano de fato causado (inteiro, limitado à defesa) e as gemas gastas nele.</summary>
    public record StrikeResult(int Dealt, IReadOnlyList<GemStack> Used);

    /// <summary>O que sobrou do contra-ataque e as gemas gastas para absorver o resto.</summary>
    public record AbsorbResult(double Unabsorbed, IReadOnlyList<GemStack> Used);

    /// <summary>
    /// Regras puras do ataque a um depósito (sem banco, sem sorteio): o dano das gemas atacantes, o contra-ataque do depósito,
    /// a absorção pelas gemas defensoras e a energia de exploração perdida. Tudo é determinístico, então a prévia é exata.
    /// </summary>
    public static class DepositCombat
    {
        // pequena tolerância para não gastar uma gema a mais por erro de ponto flutuante (ex.: 3 x 1,5)
        private const double Epsilon = 1e-9;

        /// <summary>
        /// Dano: aplica os atacantes na ordem em que vieram e PARA quando a defesa chega a zero, consumindo só as unidades necessárias
        /// (o excesso da última unidade se perde). Cada unidade causa ataque do estágio x multiplicador (gema contra depósito) x bônus da skill GemAttack.
        /// Contra-ataque: dano efetivo x CounterRatio da faixa. Absorção: os defensores, na ordem, só até cobrir o contra-ataque;
        /// cada unidade absorve defesa do estágio / multiplicador (depósito contra gema), então a fraqueza elemental absorve menos.
        /// O que não foi absorvido vira energia de exploração (EnergyPerCounterPoint por ponto, arredondado para cima).
        /// </summary>
        public static AttackOutcome Resolve(
            GameRules rules,
            DepositDTO deposit,
            DepositTierOptions tier,
            IReadOnlyList<GemStack> attackers,
            IReadOnlyList<GemStack> defenders,
            int gemAttackLevel = 0)
        {
            int defenseBefore = rules.CurrentDefense(deposit);

            StrikeResult strike = Strike(rules, deposit.Element, defenseBefore, attackers, gemAttackLevel);
            double counter = strike.Dealt * tier.CounterRatio;
            AbsorbResult absorb = Absorb(rules, deposit.Element, counter, defenders);

            return new AttackOutcome(
                DefenseBefore: defenseBefore,
                DamageDealt: strike.Dealt,
                DefenseAfter: defenseBefore - strike.Dealt,
                AttackersUsed: strike.Used,
                CounterAttack: counter,
                Absorbed: counter - absorb.Unabsorbed,
                Unabsorbed: absorb.Unabsorbed,
                DefendersUsed: absorb.Used,
                EnergyCost: CostOf(absorb.Unabsorbed, rules.Balance.Combat.EnergyPerCounterPoint));
        }

        /// <summary>Dano de uma unidade da gema contra um elemento, com o bônus da skill GemAttack (0 se ela não ataca ou o alvo é imune).</summary>
        public static double DamagePerUnit(GameRules rules, GemStack gem, Element target, int gemAttackLevel) =>
            rules.AttackOf(gem.Ore, gem.Stage) * rules.ElementMultiplier(rules.ElementOf(gem.Ore), target) * rules.GemAttackMultiplier(gemAttackLevel);

        /// <summary>O dano das gemas, na ordem dada, contra uma defesa. Para quando ela chega a zero.</summary>
        public static StrikeResult Strike(GameRules rules, Element target, int defense, IEnumerable<GemStack> attackers, int gemAttackLevel)
        {
            double remaining = defense;
            double damage = 0;
            List<GemStack> used = [];

            foreach (GemStack stack in attackers)
            {
                if (remaining <= Epsilon) break;

                double perUnit = DamagePerUnit(rules, stack, target, gemAttackLevel);
                if (perUnit <= 0) continue;

                int units = (int)Math.Min(stack.Quantity, Math.Max(1, Math.Ceiling(remaining / perUnit - Epsilon)));
                used.Add(stack with { Quantity = units });

                damage += units * perUnit;
                remaining -= units * perUnit;
            }

            // o dano total sobe para o inteiro seguinte (favorece o jogador em menos de 1 ponto e evita a defesa "presa" em 1)
            return new StrikeResult((int)Math.Clamp(Math.Ceiling(damage - Epsilon), 0, defense), used);
        }

        /// <summary>O que as gemas defensoras, na ordem dada, absorvem de um contra-ataque. Só gasta até cobri-lo.</summary>
        public static AbsorbResult Absorb(GameRules rules, Element source, double counter, IEnumerable<GemStack> defenders)
        {
            double stillToAbsorb = counter;
            List<GemStack> used = [];

            foreach (GemStack stack in defenders)
            {
                if (stillToAbsorb <= Epsilon) break;

                int defense = rules.DefenseOf(stack.Ore, stack.Stage);
                if (defense <= 0) continue;

                double multiplier = rules.ElementMultiplier(source, rules.ElementOf(stack.Ore));

                if (multiplier <= 0)
                {
                    // imune ao elemento de quem contra-ataca: uma unidade absorve tudo
                    used.Add(stack with { Quantity = 1 });
                    stillToAbsorb = 0;
                    break;
                }

                double perUnit = defense / multiplier;
                int units = (int)Math.Min(stack.Quantity, Math.Max(1, Math.Ceiling(stillToAbsorb / perUnit - Epsilon)));
                used.Add(stack with { Quantity = units });

                stillToAbsorb -= Math.Min(stillToAbsorb, units * perUnit);
            }

            return new AbsorbResult(stillToAbsorb <= Epsilon ? 0 : stillToAbsorb, used);
        }

        /// <summary>O custo (energia ou quartzo) do contra-ataque não absorvido, arredondado para cima.</summary>
        public static int CostOf(double unabsorbed, double perPoint) =>
            unabsorbed == 0 ? 0 : (int)Math.Ceiling(unabsorbed * perPoint - Epsilon);
    }
}
