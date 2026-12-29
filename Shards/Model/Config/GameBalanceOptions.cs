using Shards.Model.DTO;

namespace Shards.Model.Config
{
    /// <summary>
    /// Balanceamento do jogo, lido da seção "Shards:Balance" do appsettings.
    /// As listas começam vazias de propósito: o binder do .NET acrescenta itens à lista existente,
    /// então os valores reais ficam só no appsettings.json (fonte única).
    /// </summary>
    public class GameBalanceOptions
    {
        public const string SectionName = "Shards:Balance";

        public EnergyOptions Energy { get; set; } = new();

        public ExperienceOptions Experience { get; set; } = new();

        public DoubleDropOptions DoubleDrop { get; set; } = new();

        public MineSlotsOptions MineSlots { get; set; } = new();

        public GemAttackOptions GemAttack { get; set; } = new();

        /// <summary>Skill que aumenta o teto da energia normal (Energy.MaxEnergy é o teto no nível 0).</summary>
        public EnergyCapSkillOptions MaxEnergySkill { get; set; } = new() { MaxLevel = 5, PointsPerLevel = 10 };

        /// <summary>Skill que aumenta o teto da energia de exploração (Explore.MaxEnergy é o teto no nível 0).</summary>
        public EnergyCapSkillOptions MaxExploreEnergySkill { get; set; } = new() { MaxLevel = 6, PointsPerLevel = 6 };

        /// <summary>Melhorias do vagonete (níveis 1..N). O nível máximo da skill CartCapacity é o maior nível daqui.</summary>
        public List<CartUpgradeOptions> CartUpgrades { get; set; } = [];

        /// <summary>Receitas da oficina (uma por estágio de destino). O nível máximo da skill Workshop é o maior nível daqui.</summary>
        public List<WorkshopStepOptions> Workshop { get; set; } = [];

        /// <summary>Poções da oficina. O nível máximo da skill Alchemy é o maior nível das receitas.</summary>
        public PotionsOptions Potions { get; set; } = new();

        /// <summary>Recompensas da coleção de minérios. As cartas saem do catálogo (Ores) e os acabamentos, da oficina (Workshop).</summary>
        public CollectionOptions Collection { get; set; } = new();

        public DailyOptions Daily { get; set; } = new();

        public List<MineOptions> Mines { get; set; } = [];

        /// <summary>Tipos de produção que uma mina pode ter (Quartz é o padrão de toda mina).</summary>
        public List<ProductionOptions> Productions { get; set; } = [];

        /// <summary>Veios: o que se minera com energia nas minas dos outros jogadores.</summary>
        public VeinsOptions Veins { get; set; } = new();

        /// <summary>Ampliações do veio, pagas por mina. A skill VeinCapacity é o teto do nível.</summary>
        public List<VeinUpgradeOptions> VeinUpgrades { get; set; } = [];

        /// <summary>Catálogo de minérios: tipo, elemento, se pode ser lapidado e o ataque por estágio. Todo OreType precisa ter uma entrada.</summary>
        public List<OreOptions> Ores { get; set; } = [];

        /// <summary>Regras de combate: o ciclo de elementos e os multiplicadores de vantagem e desvantagem.</summary>
        public CombatOptions Combat { get; set; } = new();

        /// <summary>Energia de exploração: a segunda barra do jogador, só para extrair dos depósitos.</summary>
        public ExploreOptions Explore { get; set; } = new();

        /// <summary>Depósitos (minas finitas): oferta semanal, faixas de dificuldade e rotação.</summary>
        public DepositsOptions Deposits { get; set; } = new();

        /// <summary>Incursões do golem: rotas semanais que gastam quartzo e gemas lapidadas.</summary>
        public IncursionsOptions Incursions { get; set; } = new();

        /// <summary>Pré-requisitos (nível do jogador e outra skill) para subir cada nível de uma skill.</summary>
        public List<SkillRequirementOptions> SkillRequirements { get; set; } = [];
    }

    /// <summary>
    /// O veio de cada mina: Capacity minerações (o tamanho inicial), que só voltam com a mina desocupada. Um minerador por mina e uma mina por
    /// jogador. Quando não há mina que o jogador possa ocupar, abre a mina abandonada, do próprio jogo.
    /// </summary>
    public class VeinsOptions
    {
        public int Capacity { get; set; } = 300;

        /// <summary>Dias livre para um veio vazio encher, seja qual for o tamanho dele.</summary>
        public double RecoveryDays { get; set; } = 3;

        /// <summary>Fração mínima do veio para a mina poder ser ocupada (0,5 = metade).</summary>
        public double ReopenPercent { get; set; } = 0.5;

        /// <summary>Horas sem minerar (contadas da ocupação ou da última mineração) até a vaga vencer.</summary>
        public int VacancyHours { get; set; } = 72;

        /// <summary>Máximo de minas na lista de disponíveis.</summary>
        public int MaxItems { get; set; } = 20;

        /// <summary>Produção da mina abandonada.</summary>
        public OreType AbandonedProduction { get; set; } = OreType.Quartz;

        /// <summary>Teto da taxa que o dono pode cobrar dos visitantes, em % do minério base.</summary>
        public int MaxFeePercent { get; set; } = 10;

        /// <summary>A taxa com que toda mina nasce, até o dono escolher outra.</summary>
        public int DefaultFeePercent { get; set; } = 5;
    }

    /// <summary>Uma ampliação do veio: o tamanho que ele passa a ter no nível e o custo, por mina.</summary>
    public class VeinUpgradeOptions
    {
        public int Level { get; set; }

        public int Capacity { get; set; }

        public List<OreAmount> Cost { get; set; } = [];
    }

    /// <summary>Energia de exploração. Mesma regra da energia normal (regenera sem perder o resto parcial), com máximo e ritmo próprios.</summary>
    public class ExploreOptions
    {
        public int MaxEnergy { get; set; } = 72;

        /// <summary>Segundos para regenerar 1 ponto (1.200 s = 20 minutos, cerca de 10 h para encher 30).</summary>
        public int SecondsPerPoint { get; set; } = 1200;
    }

    /// <summary>
    /// Depósitos (minas finitas). A semana começa em WeekStartDay, na hora de virada das diárias (Daily.ResetHourUtc). Cada semana o
    /// jogador recebe Slots ofertas, cada uma de um minério sorteado entre os que a skill Deposits já libera (Ores[].Deposit.Tier).
    /// A defesa vem da raridade do minério (Tiers); o estoque, do valor dele. Um depósito intocado expira no fim da semana;
    /// um já atacado persiste até se esgotar.
    /// </summary>
    public class DepositsOptions
    {
        /// <summary>Dia em que a semana (e a oferta) recomeça. A hora é a das diárias.</summary>
        public DayOfWeek WeekStartDay { get; set; } = DayOfWeek.Saturday;

        /// <summary>Quantas ofertas por semana (slots de 1 a N).</summary>
        public int Slots { get; set; } = 3;

        /// <summary>Máximo de depósitos já atacados (abertos) ao mesmo tempo. Quem recusa é o ataque; aqui só o limite.</summary>
        public int MaxOpen { get; set; } = 3;

        /// <summary>Valor do prêmio (quartzo-equivalente) por ponto de defesa. Estoque em unidades = defesa x este valor / valor do minério.</summary>
        public double PrizePerDefense { get; set; } = 40;

        /// <summary>Máximo de pilhas distintas (minério + estágio) por lista (atacantes e defensores) numa chamada de ataque.</summary>
        public int MaxAttackStacks { get; set; } = 10;

        public DepositRerollOptions Reroll { get; set; } = new();

        /// <summary>A defesa derrubada volta aos poucos enquanto o depósito não se esgota.</summary>
        public DepositRegenOptions Regen { get; set; } = new();

        /// <summary>Faixas de dificuldade por raridade do minério (Tier 1 a N). O nível da skill Deposits libera as faixas.</summary>
        public List<DepositTierOptions> Tiers { get; set; } = [];
    }

    /// <summary>
    /// Regeneração da defesa de um depósito já derrubado. A cada StepHours desde a derrubada (ou desde o último ataque depois dela) volta
    /// PercentPerStep da defesa máxima, até MaxPercent. O primeiro passo só vem depois de StepHours inteiras: é a carência.
    /// Quem nunca foi derrubado não regenera (o dano parcial fica).
    /// </summary>
    public class DepositRegenOptions
    {
        public int StepHours { get; set; } = 24;

        /// <summary>Fração da defesa máxima por passo (0,05 = 5%). 0 desliga a regeneração.</summary>
        public double PercentPerStep { get; set; } = 0.05;

        /// <summary>Teto da regeneração, em fração da defesa máxima (0,2 = 20%).</summary>
        public double MaxPercent { get; set; } = 0.2;
    }

    /// <summary>
    /// Troca de uma oferta intocada. As primeiras FreePerWeek trocas da semana (somando todos os slots) são grátis;
    /// a k-ésima paga custa Cost x CostMultiplier^(k-1).
    /// </summary>
    public class DepositRerollOptions
    {
        public int FreePerWeek { get; set; } = 1;

        public OreAmount Cost { get; set; } = new() { Ore = OreType.Quartz, Quantity = 500 };

        public int CostMultiplier { get; set; } = 2;
    }

    /// <summary>Uma faixa de dificuldade (raridade): a defesa dos depósitos de minérios desta raridade e o contra-ataque deles.</summary>
    public class DepositTierOptions
    {
        /// <summary>Raridade, de 1 a N. O nível da skill Deposits libera as faixas até este número.</summary>
        public int Tier { get; set; }

        public string Name { get; set; } = "";

        public int Defense { get; set; }

        /// <summary>Fração da defesa para mais e para menos (0,2 = de 80% a 120%).</summary>
        public double DefenseVariance { get; set; }

        /// <summary>
        /// Contra-ataque do depósito por ponto de dano causado (0,05 = 5%). O que as gemas de defesa não absorvem
        /// tira energia de exploração (Combat.EnergyPerCounterPoint). Cresce nas faixas mais raras.
        /// </summary>
        public double CounterRatio { get; set; }
    }

    /// <summary>Como um minério entra num sorteio: raridade (Tier), peso e valor (quartzo-equivalente, base do tamanho do prêmio).</summary>
    public class OreDrawOptions
    {
        public int Tier { get; set; }

        public double Weight { get; set; }

        public double Value { get; set; }
    }

    /// <summary>
    /// Como um minério aparece como depósito: além do sorteio, as unidades extraídas por ponto de energia de exploração
    /// (o prêmio por energia fica parecido entre minérios) e o XP por ponto de energia.
    /// </summary>
    public class OreDepositOptions : OreDrawOptions
    {
        public int UnitsPerEnergy { get; set; } = 1;

        public int XpPerEnergy { get; set; } = 1;
    }

    /// <summary>
    /// Incursões do golem. A semana é a dos depósitos (Deposits.WeekStartDay). Cada rota é uma sequência de câmaras com minério
    /// sorteado pela raridade (Ores[].Incursion ou, sem ele, Ores[].Deposit). Nunca pagam quartzo: a carga custa quartzo e isso criaria um laço.
    /// </summary>
    public class IncursionsOptions
    {
        /// <summary>Prêmio de uma câmara, em unidades do minério = defesa x este valor / Deposit.Value do minério.</summary>
        public double PrizePerDefense { get; set; } = 40;

        /// <summary>Quartzo gasto por ponto de contra-ataque que as gemas de defesa não absorvem.</summary>
        public double QuartzPerCounterPoint { get; set; } = 20;

        /// <summary>Máximo de pilhas distintas (minério + estágio) por lista (ataque e defesa) numa carga.</summary>
        public int MaxStacks { get; set; } = 10;

        public GolemCapacityOptions Capacity { get; set; } = new();

        public GolemWorldOptions World { get; set; } = new();

        /// <summary>Rotas de 1 a N. O nível da skill Incursions libera as rotas até este número.</summary>
        public List<IncursionRouteOptions> Routes { get; set; } = [];
    }

    /// <summary>A lista dos golens dos outros jogadores.</summary>
    public class GolemWorldOptions
    {
        /// <summary>Máximo de itens em cada grupo (em rota e que voltaram).</summary>
        public int MaxItems { get; set; } = 20;

        /// <summary>Por quantas horas um golem que voltou continua na lista.</summary>
        public int ReturnedHours { get; set; } = 48;
    }

    /// <summary>Quantas gemas (ataque + defesa) o golem carrega: Base + nível da skill GolemCapacity x PerLevel.</summary>
    public class GolemCapacityOptions
    {
        public int Base { get; set; } = 20;

        public int PerLevel { get; set; } = 10;

        public int MaxLevel { get; set; } = 3;
    }

    /// <summary>Uma rota de incursão: a dificuldade, o custo e a defesa de cada câmara.</summary>
    public class IncursionRouteOptions
    {
        public int Route { get; set; }

        /// <summary>Raridade máxima (Tier do minério) sorteada na rota. A última câmara é sempre desta raridade.</summary>
        public int MaxTier { get; set; }

        public string Name { get; set; } = "";

        public int ChamberMinutes { get; set; }

        /// <summary>Quartzo por câmara, fora o contra-ataque.</summary>
        public int FuelPerChamber { get; set; }

        /// <summary>Contra-ataque por ponto de dano causado (0,05 = 5%).</summary>
        public double CounterRatio { get; set; }

        public int XpPerChamber { get; set; }

        /// <summary>Defesa de cada câmara, em ordem. O tamanho da lista é o número de câmaras.</summary>
        public List<int> Defenses { get; set; } = [];
    }

    /// <summary>
    /// Pré-requisito para subir uma skill ao nível Level: nível mínimo do jogador e, opcionalmente, outra skill num nível mínimo.
    /// Skill ou nível sem entrada aqui não tem pré-requisito.
    /// </summary>
    public class SkillRequirementOptions
    {
        public SkillType Skill { get; set; }

        public int Level { get; set; }

        public int MinPlayerLevel { get; set; }

        public SkillType? RequiresSkill { get; set; }

        public int RequiresSkillLevel { get; set; }
    }

    public class EnergyOptions
    {
        public int MaxEnergy { get; set; } = 100;

        public int CostPerMine { get; set; } = 1;

        /// <summary>Máximo de mineirações aceitas numa só chamada (campo times).</summary>
        public int MaxMinesPerRequest { get; set; } = 100;

        /// <summary>Segundos para regenerar 1 ponto (216 s = 100 pontos em 6 h).</summary>
        public int SecondsPerPoint { get; set; } = 216;
    }

    public class ExperienceOptions
    {
        /// <summary>XP acumulado para o nível N = XpFirstLevel * N * (N + 1) / 2 (15, 45, 90, 150, 225...).</summary>
        public int XpFirstLevel { get; set; } = 15;
    }

    public class DoubleDropOptions
    {
        public int MaxLevel { get; set; } = 5;

        public double ChancePerLevel { get; set; } = 0.15;
    }

    /// <summary>
    /// Skill que aumenta só o TETO de uma barra de energia (nunca o ritmo de regeneração): guarda o que se perderia com o jogador fora.
    /// O teto fica gravado no jogador e é recalculado ao subir a skill; mudar estes números com jogadores em campo pede uma migration de dados.
    /// </summary>
    public class EnergyCapSkillOptions
    {
        public int MaxLevel { get; set; }

        public int PointsPerLevel { get; set; }
    }

    /// <summary>
    /// Skill que fortalece as gemas atacantes nos depósitos: dano = ataque x elemento x (1 + nível x BonusPerLevel).
    /// Não mexe na defesa das gemas nem na renda das minas.
    /// </summary>
    public class GemAttackOptions
    {
        public int MaxLevel { get; set; } = 10;

        public double BonusPerLevel { get; set; } = 0.02;
    }

    /// <summary>
    /// Skill que libera espaços para ter mais minas: espaços = BaseSlots + nível. Com BaseSlots 1 e MaxLevel 4, o limite é de 5 minas.
    /// Cada mina nova também custa o UnlockCost dela (espaço e quartzo juntos).
    /// </summary>
    public class MineSlotsOptions
    {
        public int BaseSlots { get; set; } = 1;

        public int MaxLevel { get; set; } = 4;
    }

    /// <summary>
    /// Uma melhoria do vagonete de uma mina: o nível, a capacidade que ele passa a ter e o custo (por mina).
    /// A skill CartCapacity é o teto: com a skill no nível N, qualquer mina pode ser ampliada até o nível N.
    /// </summary>
    public class CartUpgradeOptions
    {
        public int Level { get; set; }

        public int Capacity { get; set; }

        public List<OreAmount> Cost { get; set; } = [];
    }

    /// <summary>
    /// Uma receita da oficina: gasta InputQuantity gemas do estágio anterior (a mesma gema) mais Cost em minério bruto
    /// e produz 1 gema do estágio Stage. Level é o nível da skill Workshop que libera a receita (Polished = 1, Faceted = 2).
    /// </summary>
    public class WorkshopStepOptions
    {
        public int Level { get; set; }

        /// <summary>Estágio produzido (Polished ou Faceted). O estágio consumido é o anterior.</summary>
        public ItemStage Stage { get; set; }

        public int InputQuantity { get; set; }

        public List<OreAmount> Cost { get; set; } = [];
    }

    /// <summary>
    /// Poções: misturas de gemas brutas que recuperam energia, sempre até o teto da barra. O limite diário é o que segura o ganho de XP
    /// da mineração ativa e a extração extra dos depósitos (as receitas sozinhas não bastam).
    /// </summary>
    public class PotionsOptions
    {
        /// <summary>Quantas poções podem recuperar cada barra por dia do jogo. Uma poção das duas barras conta nas duas.</summary>
        public int UsesPerBarPerDay { get; set; } = 1;

        public List<PotionRecipeOptions> Recipes { get; set; } = [];
    }

    /// <summary>Uma receita de poção. Em receita com Energy, a soma das gemas de mina deve superar o que essa energia rende (senão vira ciclo infinito).</summary>
    public class PotionRecipeOptions
    {
        public PotionType Type { get; set; }

        /// <summary>Nível da skill Alchemy que libera a receita.</summary>
        public int Level { get; set; }

        /// <summary>Energia normal recuperada.</summary>
        public int Energy { get; set; }

        /// <summary>Energia de exploração recuperada.</summary>
        public int ExploreEnergy { get; set; }

        /// <summary>Minérios brutos gastos por poção (pelo menos 2 diferentes).</summary>
        public List<OreAmount> Cost { get; set; } = [];
    }

    /// <summary>
    /// Recompensas da coleção: uma por acabamento obtido em cada carta, paga uma vez só no resgate.
    /// Só XP e quartzo, para a recompensa nunca desbloquear outra carta.
    /// </summary>
    public class CollectionOptions
    {
        public List<CollectionStageRewardOptions> Stages { get; set; } = [];
    }

    public class CollectionStageRewardOptions
    {
        public ItemStage Stage { get; set; }

        public int Xp { get; set; }

        public int Quartz { get; set; }
    }

    /// <summary>
    /// Missões diárias. O dia vira em ResetHourUtc (3 = meia-noite em Brasília). Cada dia o jogador recebe MissionsPerDay tarefas
    /// (Login mais sorteadas) e, ao resgatar todas, pode resgatar o baú; dias seguidos de baú formam a sequência (streak).
    /// </summary>
    public class DailyOptions
    {
        public int ResetHourUtc { get; set; } = 3;

        public int MissionsPerDay { get; set; } = 3;

        public DailyChestOptions Chest { get; set; } = new();

        public DailyStreakOptions Streak { get; set; } = new();
    }

    public class DailyChestOptions
    {
        public int Xp { get; set; } = 10;

        public int Quartz { get; set; } = 100;
    }

    /// <summary>
    /// Bônus da sequência: o baú do dia N do ciclo paga Quartz + (N - 1) * QuartzPerDay; no último dia do ciclo o total é multiplicado por
    /// CycleBonusMultiplier. Depois do ciclo recomeça. Faltar um dia zera a sequência.
    /// </summary>
    public class DailyStreakOptions
    {
        public int CycleDays { get; set; } = 7;

        public int QuartzPerDay { get; set; } = 20;

        public int CycleBonusMultiplier { get; set; } = 2;
    }

    public class MineOptions
    {
        public int MineNumber { get; set; }

        public int CartCapacity { get; set; } = 100;

        public double OresPerMinute { get; set; } = 0.33;

        /// <summary>Custo para desbloquear esta mina. Vazio na mina inicial.</summary>
        public List<OreAmount> UnlockCost { get; set; } = [];
    }

    /// <summary>
    /// Um tipo de produção de mina: o que ela sorteia a cada mineração e a cada minério do vagonete, e quanto custa
    /// pôr uma mina nele. Voltar ao Quartz é de graça (SwitchCost vazio).
    /// </summary>
    public class ProductionOptions
    {
        /// <summary>Minério em que a mina se especializa.</summary>
        public OreType Focus { get; set; }

        /// <summary>Custo, por mina e a cada mudança, para passar a produzir este tipo.</summary>
        public List<OreAmount> SwitchCost { get; set; } = [];

        public List<DropOptions> Drops { get; set; } = [];
    }

    /// <summary>
    /// Uma entrada do catálogo de minérios. Um minério novo é uma linha aqui mais o valor no enum OreType (sem lista fixa no código).
    /// </summary>
    public class OreOptions
    {
        public OreType Ore { get; set; }

        public OreKind Kind { get; set; }

        /// <summary>Elemento do minério (Neutral para a moeda e para exclusivos neutros).</summary>
        public Element Element { get; set; } = Element.Neutral;

        /// <summary>A oficina aceita lapidar este minério. A ametista só será craftable quando for possível obtê-la.</summary>
        public bool Craftable { get; set; }

        /// <summary>Ataque por estágio (Polished e Faceted). Gema bruta (Raw) não ataca.</summary>
        public Dictionary<ItemStage, int> Attack { get; set; } = new();

        /// <summary>Defesa por estágio (Polished e Faceted): quanto a gema absorve do contra-ataque. Gema bruta (Raw) não defende.</summary>
        public Dictionary<ItemStage, int> Defense { get; set; } = new();

        /// <summary>Como o minério aparece em depósitos; nulo se não aparece (a moeda e os exclusivos das incursões).</summary>
        public OreDepositOptions? Deposit { get; set; }

        /// <summary>Só para os exclusivos das incursões: como o minério é sorteado nas câmaras. Quem tem Deposit já sai nas incursões com aqueles valores.</summary>
        public OreDrawOptions? Incursion { get; set; }
    }

    /// <summary>
    /// Combate. Effectiveness é a matriz de efetividade (atacante x defensor): o multiplicador que o ataque de um elemento recebe contra
    /// a defesa de outro (1,5 = vantagem; 0,75 = desvantagem; 0 = imune). Par que não aparece na matriz vale 1.
    /// </summary>
    public class CombatOptions
    {
        public List<EffectivenessOptions> Effectiveness { get; set; } = [];

        /// <summary>
        /// Pontos de energia de exploração perdidos por ponto de contra-ataque que as gemas de defesa não absorveram
        /// (a conta fecha com o custo de defender: ver SIMULACAO-ECONOMIA.md).
        /// </summary>
        public double EnergyPerCounterPoint { get; set; } = 3;
    }

    public class EffectivenessOptions
    {
        public Element Attacker { get; set; }

        public Element Defender { get; set; }

        public double Multiplier { get; set; } = 1;
    }

    public class DropOptions
    {
        public OreType Ore { get; set; }

        /// <summary>Peso relativo do sorteio (0.85 e 0.15 somam 1, mas a soma é normalizada).</summary>
        public double Chance { get; set; }

        public int Xp { get; set; }
    }
}
