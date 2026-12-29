using Shards.Model.Config;
using Shards.Model.DTO;

namespace Shards.Model.Rules
{
    public record MissionReward(int Xp, IReadOnlyList<OreAmount> Ores);

    public record MissionDefinition(MissionType Type, string Name, string Description, int Goal, MissionReward Reward);

    /// <summary>
    /// Definição das missões (no código). O progresso de cada jogador fica em PlayerMissionDTO.
    /// A ordem da lista é a ordem da cadeia: ao resgatar uma missão, a seguinte é ativada.
    /// </summary>
    public static class MissionCatalog
    {
        /// <summary>
        /// As gemas iniciais, que Collector e FullSet pedem. Lista fixa de propósito: o catálogo de minérios cresce, e uma missão que exigisse
        /// todos mudaria de alvo a cada minério novo e travaria a cadeia de quem está nela.
        /// </summary>
        public static IReadOnlyList<OreType> StarterGems { get; } = [OreType.Ruby, OreType.Sapphire, OreType.Emerald];

        public static IReadOnlyList<MissionDefinition> All { get; } =
        [
            // --- começo do jogo: minerar, expandir as minas, ampliar o vagonete e o drop duplo (a renda de quartzo vem antes da munição)
            new(MissionType.FirstPickaxe, "Primeira Picaretagem", "Escolha uma mina livre e gaste 10 pontos de energia minerando.", 10,
                new MissionReward(15, [])),

            new(MissionType.Specialization, "Especialização", "Abra o perfil e distribua seu primeiro ponto de habilidade.", 1,
                new MissionReward(0, [new OreAmount { Ore = OreType.Quartz, Quantity = 25 }])),

            new(MissionType.OperationalExpansion, "Expansão Operacional", "Junte 200 Quartzo, libere um espaço de mina com um ponto de habilidade em MineSlots e compre a segunda mina.", 1,
                new MissionReward(0, [])),

            new(MissionType.CartTraining, "Treinamento de Vagonete", "Gaste um ponto de habilidade em Vagonete (CartCapacity).", 1,
                new MissionReward(20, [])),

            new(MissionType.CartUpgrade, "Vagonete Ampliado", "Amplie o vagonete de uma de suas minas.", 1,
                new MissionReward(30, [new OreAmount { Ore = OreType.Quartz, Quantity = 50 }])),

            new(MissionType.DoubleDropTraining, "Primeira Sorte", "Gaste um ponto de habilidade em Drop Duplo (DoubleDrop).", 1,
                new MissionReward(30, [new OreAmount { Ore = OreType.Quartz, Quantity = 100 }])),

            new(MissionType.FullCart, "Vagonete Cheio", "Esvazie um vagonete que chegou à capacidade máxima.", 1,
                new MissionReward(15, [new OreAmount { Ore = OreType.Quartz, Quantity = 100 }])),

            new(MissionType.ThirdMine, "Terceira Mina", "Tenha três minas.", 1,
                new MissionReward(30, [new OreAmount { Ore = OreType.Quartz, Quantity = 300 }])),

            new(MissionType.NameMine, "Batismo", "Dê um nome a uma de suas minas.", 1,
                new MissionReward(10, [])),

            // o vagonete vem antes de cada mina de gema: quem troca minas cedo demais fica sem quartzo para crescer.
            // As missões que pedem gema devolvem ao menos o custo da troca de produção
            new(MissionType.CartLevel2, "Vagonete Espaçoso", "Leve o vagonete de uma de suas minas ao nível 2.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            new(MissionType.FirstGem, "Primeira Gema", "Escolha uma gema para uma de suas minas produzir.", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 150 }])),

            new(MissionType.CartLevel3, "Vagonete Reforçado", "Leve o vagonete de uma de suas minas ao nível 3.", 1,
                new MissionReward(60, [new OreAmount { Ore = OreType.Quartz, Quantity = 400 }])),

            new(MissionType.Diversification, "Diversificação", "Tenha duas minas produzindo gemas diferentes.", 1,
                new MissionReward(30, [new OreAmount { Ore = OreType.Quartz, Quantity = 600 }])),

            new(MissionType.DoubleLuck, "Dupla Sorte", "Leve a habilidade DoubleDrop ao nível 3.", 1,
                new MissionReward(30, [])),

            new(MissionType.Collector, "Colecionador", "Obtenha as três gemas iniciais: Rubi, Safira e Esmeralda (em qualquer estágio).", 1,
                new MissionReward(20, [new OreAmount { Ore = OreType.Quartz, Quantity = 1000 }])),

            // --- oficina (exige um nível mínimo do jogador): só depois de a renda estar de pé
            new(MissionType.OpenWorkshop, "Abrir a Oficina", "Gaste um ponto de habilidade em Oficina (Workshop). Exige um nível mínimo do jogador.", 1,
                new MissionReward(30, [new OreAmount { Ore = OreType.Quartz, Quantity = 100 }])),

            new(MissionType.FirstPolish, "Primeira Lapidação", "Pole uma gema na Oficina.", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 600 }])),

            new(MissionType.PolishBatch, "Polimento em Lote", "Pole 10 gemas na Oficina.", 10,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 500 }])),

            new(MissionType.FirstFacet, "Gema Facetada", "Faceteie uma gema na Oficina.", 1,
                new MissionReward(100, [])),

            new(MissionType.FullSet, "Trio Facetado", "Tenha uma gema facetada de cada uma das três iniciais: Rubi, Safira e Esmeralda.", 1,
                new MissionReward(60, [new OreAmount { Ore = OreType.Quartz, Quantity = 500 }])),

            new(MissionType.FacetBatch, "Mestre Lapidador", "Faceteie 5 gemas na Oficina.", 5,
                new MissionReward(80, [new OreAmount { Ore = OreType.Quartz, Quantity = 1000 }])),

            // a energia máxima libera antes dos depósitos: preenche a espera até o nível deles
            new(MissionType.MaxEnergyTraining, "Fôlego Extra", "Gaste um ponto de habilidade em Energia máxima (MaxEnergy). Exige um nível mínimo do jogador.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            // poções: a primeira receita usa gemas que o Colecionador já garantiu
            new(MissionType.AlchemyTraining, "Aprendiz de Alquimista", "Gaste um ponto de habilidade em Alquimia (Alchemy). Exige a Oficina e um nível mínimo do jogador.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            new(MissionType.FirstBrew, "Primeira Mistura", "Crie uma poção na Oficina.", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 300 }])),

            new(MissionType.FirstPotion, "Primeiro Gole", "Use uma poção para recuperar energia.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            // o veio: só depende do próprio jogador, então não trava a cadeia. Nenhuma missão pede para definir a taxa, senão todos cobrariam
            new(MissionType.VeinTraining, "Veio Profundo", "Gaste um ponto de habilidade em Veio Profundo (VeinCapacity). Exige três espaços de mina e um nível mínimo do jogador.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            new(MissionType.VeinUpgrade, "Mina Convidativa", "Amplie o veio de uma de suas minas.", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 300 }])),

            // --- depósitos (skill Deposits; exige oficina e um nível mínimo do jogador)
            new(MissionType.OpenDeposits, "Abrir os Depósitos", "Gaste um ponto de habilidade em Depósitos (Deposits). Exige a Oficina e um nível mínimo do jogador.", 1,
                new MissionReward(40, [new OreAmount { Ore = OreType.Quartz, Quantity = 200 }])),

            new(MissionType.FirstAttack, "Primeiro Ataque", "Ataque um depósito com gemas lapidadas.", 1,
                new MissionReward(50, [])),

            new(MissionType.VaultOpened, "Cofre Aberto", "Derrube a defesa de um depósito.", 1,
                new MissionReward(80, [new OreAmount { Ore = OreType.Quartz, Quantity = 500 }])),

            new(MissionType.Extractor, "Extrator", "Extraia 100 unidades de minério de depósitos.", 100,
                new MissionReward(100, [new OreAmount { Ore = OreType.Quartz, Quantity = 1000 }])),

            new(MissionType.DepositDepleted, "Até a Última Pedra", "Esgote o estoque de um depósito. Se a defesa voltar, ataque de novo.", 1,
                new MissionReward(120, [new OreAmount { Ore = OreType.Quartz, Quantity = 1500 }])),

            new(MissionType.GemAttackTraining, "Gemas Afiadas", "Gaste um ponto de habilidade em Ataque das gemas (GemAttack).", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 700 }])),

            new(MissionType.MaxExploreTraining, "Explorador Incansável", "Gaste um ponto de habilidade em Exploração máxima (MaxExploreEnergy).", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 300 }])),

            // --- incursões: antes do Elixir, que depende da sorte de encontrar ametista
            new(MissionType.IncursionTraining, "Despertar do Golem", "Gaste um ponto de habilidade em Incursões (Incursions).", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 300 }])),

            new(MissionType.FirstIncursion, "Primeira Incursão", "Abasteça o golem e envie-o em uma rota.", 1,
                new MissionReward(60, [new OreAmount { Ore = OreType.Quartz, Quantity = 500 }])),

            new(MissionType.RouteCleared, "Rota Limpa", "Vença todas as câmaras de uma rota e colete o que o golem trouxe.", 1,
                new MissionReward(120, [new OreAmount { Ore = OreType.Quartz, Quantity = 1000 }])),

            new(MissionType.GolemCapacityTraining, "Ombros de Pedra", "Gaste um ponto de habilidade em Carga do golem (GolemCapacity).", 1,
                new MissionReward(50, [new OreAmount { Ore = OreType.Quartz, Quantity = 500 }])),

            // exige ametista, que só vem dos depósitos e das incursões mais difíceis: por isso só aparece no fim
            new(MissionType.AncestralBrew, "Segredo Ancestral", "Crie um Elixir Ancestral na Oficina. Leva ametista, que vem dos depósitos e das rotas de incursão mais difíceis.", 1,
                new MissionReward(120, [new OreAmount { Ore = OreType.Quartz, Quantity = 1500 }])),

            // meta longa: não rende para quem entra todo dia, então fica por último para não travar as outras
            new(MissionType.CartLevel6, "Vagonete de Longo Curso", "Leve o vagonete de uma de suas minas ao nível 6.", 1,
                new MissionReward(150, [new OreAmount { Ore = OreType.Quartz, Quantity = 2000 }])),
        ];

        public static MissionDefinition First => All[0];

        public static MissionDefinition Get(MissionType type) =>
            All.FirstOrDefault(m => m.Type == type) ?? throw new ArgumentOutOfRangeException(nameof(type), type, "Missão inexistente no catálogo.");

        /// <summary>Próxima missão da cadeia, ou null se for a última.</summary>
        public static MissionDefinition? Next(MissionType type)
        {
            for (int i = 0; i < All.Count - 1; i++)
                if (All[i].Type == type) return All[i + 1];

            return null;
        }
    }
}
