using Shards.Model.DTO;

namespace Shards.Model.Res
{
    public record OreAmountRes
    {
        public OreType OreType { get; set; }

        public int Quantity { get; set; }
    }

    public record PlayerRes
    {
        /// <summary>Código público do jogador, o que os outros recebem.</summary>
        public Guid PublicId { get; set; }

        /// <summary>Como os outros o veem: o apelido ou o nome automático.</summary>
        public string Name { get; set; } = "";

        /// <summary>Só o apelido; nulo com o nome automático.</summary>
        public string? Nickname { get; set; }

        public int Level { get; set; }

        public int Experience { get; set; }

        public int ExperienceToNextLevel { get; set; }

        public int SkillPoints { get; set; }

        public int Energy { get; set; }

        public int MaxEnergy { get; set; }

        /// <summary>Segundos para regenerar 1 ponto de energia (vem da configuração; o cliente usa para a barra ao vivo).</summary>
        public int SecondsPerEnergy { get; set; }

        /// <summary>Quando o próximo ponto de energia chega; nulo com a energia cheia.</summary>
        public DateTime? NextEnergyAtUtc { get; set; }

        /// <summary>Energia de exploração (segunda barra, só para extrair dos depósitos). Já vem regenerada até agora.</summary>
        public int ExploreEnergy { get; set; }

        public int ExploreMaxEnergy { get; set; }

        /// <summary>Segundos para regenerar 1 ponto de energia de exploração (vem da configuração).</summary>
        public int ExploreSecondsPerEnergy { get; set; }

        /// <summary>Quando o próximo ponto de energia de exploração chega; nulo com a barra cheia.</summary>
        public DateTime? NextExploreEnergyAtUtc { get; set; }
    }

    public record SkillRes
    {
        public SkillType Type { get; set; }

        public int Level { get; set; }

        public int MaxLevel { get; set; }

        /// <summary>Pontos que cada nível soma ao teto da barra (skills MaxEnergy e MaxExploreEnergy); nulo nas demais.</summary>
        public int? PointsPerLevel { get; set; }

        /// <summary>O que falta para subir o próximo nível (nível do jogador e outra skill); nulo no nível máximo ou sem pré-requisito.</summary>
        public SkillRequirementRes? NextRequirement { get; set; }
    }

    /// <summary>Pré-requisito do próximo nível de uma skill. Met = o jogador já atende e o ponto pode ser distribuído (se tiver pontos).</summary>
    public record SkillRequirementRes
    {
        public int MinPlayerLevel { get; set; }

        public SkillType? RequiresSkill { get; set; }

        public int RequiresSkillLevel { get; set; }

        public bool Met { get; set; }
    }

    public record MineStateRes
    {
        public int MineNumber { get; set; }

        /// <summary>Nome dado pelo jogador; nulo = sem nome próprio. Vem sempre na resposta, mesmo nulo.</summary>
        public string? Name { get; set; }

        /// <summary>Minério em que a mina se especializa (Quartz por padrão).</summary>
        public OreType Production { get; set; }

        public int CartCapacity { get; set; }

        /// <summary>Nível da melhoria do vagonete (0 = capacidade inicial).</summary>
        public int CartLevel { get; set; }

        public int CartAmount { get; set; }

        /// <summary>Quando o vagonete enche; nulo se a mina não gera minérios.</summary>
        public DateTime? CartFullAtUtc { get; set; }

        public double OresPerMinute { get; set; }

        /// <summary>O veio da mina, que só os outros jogadores mineram, e quem está nele.</summary>
        public required OwnVeinRes Vein { get; set; }
    }

    public record MissionRewardRes
    {
        public int Xp { get; set; }

        public List<OreAmountRes> Ores { get; set; } = [];
    }

    public record MissionRes
    {
        public MissionType Type { get; set; }

        public required string Name { get; set; }

        public required string Description { get; set; }

        public MissionStatus Status { get; set; }

        public int Progress { get; set; }

        public int Goal { get; set; }

        public required MissionRewardRes Reward { get; set; }
    }

    public record NextMineRes
    {
        public int MineNumber { get; set; }

        public List<OreAmountRes> Cost { get; set; } = [];

        /// <summary>O inventário atual cobre o custo.</summary>
        public bool CanAfford { get; set; }

        /// <summary>Há espaço livre para mais uma mina (skill MineSlots). Sem espaço, comprar dá MineSlotsFull.</summary>
        public bool HasSlot { get; set; }
    }

    /// <summary>Espaços de mina: quantas o jogador tem e quantas pode ter.</summary>
    public record MineSlotsRes
    {
        public int Used { get; set; }

        public int Total { get; set; }
    }

    /// <summary>A próxima melhoria do vagonete de uma mina.</summary>
    public record NextCartUpgradeRes
    {
        public int Level { get; set; }

        /// <summary>Capacidade do vagonete depois da melhoria.</summary>
        public int Capacity { get; set; }

        public List<OreAmountRes> Cost { get; set; } = [];

        /// <summary>O inventário atual cobre o custo (sem contar o que o vagonete entregaria na melhoria).</summary>
        public bool CanAfford { get; set; }

        /// <summary>A skill CartCapacity já está num nível que permite esta melhoria. Se não, subir dá CartUpgradeLocked.</summary>
        public bool SkillAllows { get; set; }
    }

    /// <summary>O estado da melhoria do vagonete de cada mina. Next é nulo quando a mina já está no nível máximo.</summary>
    public record MineCartUpgradeRes
    {
        public int MineNumber { get; set; }

        public int CartLevel { get; set; }

        public NextCartUpgradeRes? Next { get; set; }
    }

    /// <summary>O estado da ampliação do veio de cada mina, no mesmo formato de MineCartUpgradeRes. Capacity é o tamanho do veio.</summary>
    public record MineVeinUpgradeRes
    {
        public int MineNumber { get; set; }

        public int VeinLevel { get; set; }

        public NextCartUpgradeRes? Next { get; set; }
    }

    public record DropRes
    {
        public OreType OreType { get; set; }

        /// <summary>Probabilidade de 0 a 1, já normalizada pela soma da tabela.</summary>
        public double Chance { get; set; }

        public int Xp { get; set; }
    }

    /// <summary>Um tipo de produção que o jogador pode escolher para uma mina.</summary>
    public record ProductionOptionRes
    {
        public OreType Focus { get; set; }

        /// <summary>Custo, por mina, para passar a produzir este tipo. Vazio quando é de graça (Quartz).</summary>
        public List<OreAmountRes> SwitchCost { get; set; } = [];

        public List<DropRes> Drops { get; set; } = [];

        /// <summary>O inventário atual cobre o custo (sem contar o que o vagonete entregaria na troca).</summary>
        public bool CanAfford { get; set; }
    }

    /// <summary>Por gema, o que o jogador tem do estágio consumido e se consegue fazer ao menos 1 lapidação agora.</summary>
    public record WorkshopGemRes
    {
        public OreType OreType { get; set; }

        /// <summary>Quantas gemas do estágio consumido o jogador tem (por exemplo, brutas para a receita Polished).</summary>
        public int Available { get; set; }

        /// <summary>O inventário cobre as gemas e o quartzo de 1 lapidação. Não considera a skill (ver SkillAllows).</summary>
        public bool CanAfford { get; set; }
    }

    /// <summary>Uma receita da oficina: produz 1 gema do estágio Stage a partir de InputQuantity gemas do estágio anterior.</summary>
    public record WorkshopRecipeRes
    {
        /// <summary>Estágio produzido (Polished ou Faceted).</summary>
        public ItemStage Stage { get; set; }

        /// <summary>Nível da skill Workshop que libera a receita.</summary>
        public int Level { get; set; }

        /// <summary>Gemas do estágio anterior consumidas por gema produzida.</summary>
        public int InputQuantity { get; set; }

        /// <summary>Minério bruto consumido por gema produzida.</summary>
        public List<OreAmountRes> Cost { get; set; } = [];

        /// <summary>A skill Workshop já permite a receita. Se não, craft dá WorkshopLocked.</summary>
        public bool SkillAllows { get; set; }

        public List<WorkshopGemRes> Gems { get; set; } = [];
    }

    /// <summary>Ataque de um minério num estágio (só Polished e Faceted atacam).</summary>
    public record OreAttackRes
    {
        public ItemStage Stage { get; set; }

        public int Attack { get; set; }
    }

    /// <summary>Defesa de um minério num estágio (só Polished e Faceted defendem).</summary>
    public record OreDefenseRes
    {
        public ItemStage Stage { get; set; }

        public int Defense { get; set; }
    }

    /// <summary>Uma entrada do catálogo de minérios: tipo, elemento, se a oficina lapida e o ataque por estágio.</summary>
    public record OreInfoRes
    {
        public OreType OreType { get; set; }

        public OreKind Kind { get; set; }

        public Element Element { get; set; }

        public bool Craftable { get; set; }

        public List<OreAttackRes> Attack { get; set; } = [];

        public List<OreDefenseRes> Defense { get; set; } = [];

        /// <summary>Raridade do minério como depósito (o mesmo valor de deposits.items[].rarity); nulo se ele não aparece em depósitos (quartzo e exclusivos das incursões).</summary>
        public int? Rarity { get; set; }

        /// <summary>Primeira rota de incursão em que o minério pode sair; nulo se em nenhuma.</summary>
        public int? IncursionRoute { get; set; }
    }

    /// <summary>Um par da matriz de efetividade: o ataque do atacante contra a defesa do defensor é multiplicado por Multiplier.</summary>
    public record EffectivenessRes
    {
        public Element Attacker { get; set; }

        public Element Defender { get; set; }

        public double Multiplier { get; set; }
    }

    /// <summary>Regras de combate: a matriz de efetividade entre elementos. Par ausente vale 1.</summary>
    public record CombatRes
    {
        public List<EffectivenessRes> Effectiveness { get; set; } = [];

        /// <summary>Energia de exploração perdida por ponto de contra-ataque que as gemas de defesa não absorvem.</summary>
        public double EnergyPerCounterPoint { get; set; }

        /// <summary>Aumento do dano das gemas atacantes por nível da skill GemAttack (0,02 = +2% por nível).</summary>
        public double GemAttackBonusPerLevel { get; set; }
    }

    /// <summary>Resposta de GET /shards/state: o estado completo do jogador.</summary>
    public record ShardsStateRes
    {
        public DateTime ServerTimeUtc { get; set; }

        public required PlayerRes Player { get; set; }

        public List<SkillRes> Skills { get; set; } = [];

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<MineStateRes> Mines { get; set; } = [];

        /// <summary>A mina de outro jogador que ele ocupa; nula se nenhuma.</summary>
        public VeinRes? CurrentVein { get; set; }

        /// <summary>Missões visíveis: ativas, ou concluídas ainda não resgatadas.</summary>
        public List<MissionRes> Missions { get; set; } = [];

        /// <summary>Próxima mina à venda; nulo se não houver.</summary>
        public NextMineRes? NextMine { get; set; }

        public required MineSlotsRes MineSlots { get; set; }

        /// <summary>Produções que podem ser escolhidas por mina, com custo e probabilidades.</summary>
        public List<ProductionOptionRes> Productions { get; set; } = [];

        /// <summary>Melhoria do vagonete de cada mina: nível atual e próxima melhoria (custo, skill e saldo).</summary>
        public List<MineCartUpgradeRes> CartUpgrades { get; set; } = [];

        /// <summary>Ampliação do veio de cada mina: nível atual e próxima (custo, skill e saldo).</summary>
        public List<MineVeinUpgradeRes> VeinUpgrades { get; set; } = [];

        /// <summary>Teto da taxa que o dono pode cobrar, em %.</summary>
        public int MaxVeinFeePercent { get; set; }

        /// <summary>Receitas da oficina, com custo, skill e saldo por gema.</summary>
        public List<WorkshopRecipeRes> Workshop { get; set; } = [];

        /// <summary>Poções: receitas, estoque e usos restantes de hoje. Vem sempre, mesmo sem a skill Alchemy.</summary>
        public required PotionsStateRes Potions { get; set; }

        /// <summary>Catálogo de minérios (tipo, elemento, ataque por estágio). Vem da configuração.</summary>
        public List<OreInfoRes> Ores { get; set; } = [];

        /// <summary>Coleção: uma carta por minério que não é moeda, com os acabamentos obtidos e as recompensas. Vem sempre.</summary>
        public List<CollectionCardRes> Collection { get; set; } = [];

        /// <summary>Ciclo de elementos e multiplicadores de combate.</summary>
        public required CombatRes Combat { get; set; }

        /// <summary>Missões diárias; nulo até o jogador resgatar a Missão 1.</summary>
        public DailyStateRes? Daily { get; set; }

        /// <summary>Depósitos (minas finitas): ofertas da semana e trocas; nulo até liberar a oficina (skill Workshop).</summary>
        public DepositsStateRes? Deposits { get; set; }

        /// <summary>Incursões do golem: as rotas da semana e a capacidade; nulo até o jogador ter a skill Incursions.</summary>
        public IncursionsStateRes? Incursions { get; set; }
    }
}
