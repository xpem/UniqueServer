using Shards.Model.DTO;

namespace Shards.Model.Res
{
    /// <summary>Uma câmara da rota, como o jogador a vê antes de enviar o golem.</summary>
    public record IncursionChamberRes
    {
        public int Number { get; set; }

        public OreType OreType { get; set; }

        public Element Element { get; set; }

        public int Defense { get; set; }

        /// <summary>Unidades brutas do minério que a câmara paga.</summary>
        public int Reward { get; set; }

        /// <summary>O golem já venceu a câmara. Com a rota em andamento, muda com o relógio (ver EndsAtUtc).</summary>
        public bool Cleared { get; set; }

        /// <summary>Quando o golem vence a câmara; nulo nas que ele não vence e antes do envio.</summary>
        public DateTime? EndsAtUtc { get; set; }

        /// <summary>Quartzo do custo fixo, gasto quando o golem entra na câmara. Zero antes do envio e nas câmaras em que ele não entra.</summary>
        public int Fuel { get; set; }

        /// <summary>Quartzo do contra-ataque, gasto quando a câmara é vencida.</summary>
        public int CounterFuel { get; set; }

        /// <summary>Gemas gastas quando a câmara é vencida (ataque e defesa juntas).</summary>
        public List<GemStackRes> GemsUsed { get; set; } = [];
    }

    /// <summary>O que o golem levou no envio.</summary>
    public record IncursionLoadRes
    {
        public int Quartz { get; set; }

        /// <summary>Ataque e defesa juntas, somadas por gema e estágio.</summary>
        public List<GemStackRes> Gems { get; set; } = [];
    }

    /// <summary>Uma rota de incursão da semana.</summary>
    public record IncursionRes
    {
        public int Id { get; set; }

        public int Route { get; set; }

        /// <summary>Nome da dificuldade (Light, Medium, Hard).</summary>
        public string Name { get; set; } = "";

        public IncursionStatus Status { get; set; }

        /// <summary>A skill Incursions já permite esta rota.</summary>
        public bool SkillAllows { get; set; }

        /// <summary>O golem pode ser enviado agora (a carga é conferida no envio).</summary>
        public bool CanSend { get; set; }

        /// <summary>Duração de cada câmara, em minutos.</summary>
        public int ChamberMinutes { get; set; }

        /// <summary>Quartzo gasto por câmara, fora o contra-ataque.</summary>
        public int FuelPerChamber { get; set; }

        /// <summary>Contra-ataque por ponto de defesa derrubado (0,05 = 5%).</summary>
        public double CounterRatio { get; set; }

        public int XpPerChamber { get; set; }

        public DateTime? SentAtUtc { get; set; }

        /// <summary>Quando o golem termina. A partir daí a rota fica Finished e pode ser coletada.</summary>
        public DateTime? EndsAtUtc { get; set; }

        /// <summary>Só em Finished e Collected.</summary>
        public IncursionEndReason? EndReason { get; set; }

        /// <summary>A carga levada; nulo antes do envio. O gasto está em cada câmara.</summary>
        public IncursionLoadRes? Load { get; set; }

        public List<IncursionChamberRes> Chambers { get; set; } = [];
    }

    /// <summary>Bloco de incursões em GET /shards/state. Nulo até o jogador ter a skill Incursions.</summary>
    public record IncursionsStateRes
    {
        /// <summary>Quando as rotas da semana trocam.</summary>
        public DateTime ResetsAtUtc { get; set; }

        /// <summary>Quartzo gasto por ponto de contra-ataque que as gemas de defesa não absorvem.</summary>
        public double QuartzPerCounterPoint { get; set; }

        /// <summary>Quantas gemas o golem carrega agora (ataque + defesa), já com a skill GolemCapacity.</summary>
        public int Capacity { get; set; }

        /// <summary>A incursão que está com o golem, em andamento ou à espera da coleta; nulo se ele está livre.</summary>
        public int? ActiveId { get; set; }

        /// <summary>As rotas da semana, inclusive as que a skill ainda não permite, e a que está com o golem, mesmo de outra semana.</summary>
        public List<IncursionRes> Items { get; set; } = [];
    }

    /// <summary>O que aconteceu (ou aconteceria) numa câmara.</summary>
    public record IncursionChamberResultRes
    {
        public int Number { get; set; }

        public bool Cleared { get; set; }

        /// <summary>Quartzo do custo fixo. Zero numa câmara em que o golem não entrou.</summary>
        public int Fuel { get; set; }

        /// <summary>Quartzo gasto com o contra-ataque não absorvido.</summary>
        public int CounterFuel { get; set; }

        public List<GemStackRes> AttackersUsed { get; set; } = [];

        public List<GemStackRes> DefendersUsed { get; set; } = [];

        /// <summary>O prêmio da câmara (só é pago se Cleared).</summary>
        public required OreAmountRes Reward { get; set; }
    }

    /// <summary>O que o golem traz de volta sem usar.</summary>
    public record IncursionLeftoversRes
    {
        public int Quartz { get; set; }

        public List<GemStackRes> Gems { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/incursions/{id}/send.</summary>
    public record SendIncursionRes
    {
        public bool Preview { get; set; }

        /// <summary>O envio real com esta carga daria certo.</summary>
        public bool CanConfirm { get; set; }

        /// <summary>Código do erro que o envio real daria (GolemBusy, GolemOverloaded, NotEnoughResources, InvalidSupplies); nulo se nenhum.</summary>
        public string? Blocker { get; set; }

        public int ChambersCleared { get; set; }

        public IncursionEndReason EndReason { get; set; }

        /// <summary>Quando o golem termina, se sair agora.</summary>
        public DateTime EndsAtUtc { get; set; }

        public int XpGained { get; set; }

        /// <summary>Gemas na carga (ataque + defesa), para comparar com a capacidade.</summary>
        public int Load { get; set; }

        public int Capacity { get; set; }

        public List<IncursionChamberResultRes> Chambers { get; set; } = [];

        public required IncursionLeftoversRes Leftovers { get; set; }

        /// <summary>Inventário completo (todos os estágios). Na prévia, como está agora; no envio, já sem a carga.</summary>
        public required InventoryRes Inventory { get; set; }

        public required IncursionsStateRes Incursions { get; set; }

        /// <summary>Missões que mudaram nesta ação (só no envio real).</summary>
        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/incursions/{id}/recall.</summary>
    public record RecallIncursionRes
    {
        public required IncursionsStateRes Incursions { get; set; }
    }

    /// <summary>Resposta de POST /shards/incursions/{id}/collect.</summary>
    public record CollectIncursionRes
    {
        /// <summary>Os prêmios das câmaras vencidas, somados por minério.</summary>
        public List<OreAmountRes> Rewards { get; set; } = [];

        public required IncursionLeftoversRes Leftovers { get; set; }

        public int XpGained { get; set; }

        public bool LevelUp { get; set; }

        public int ChambersCleared { get; set; }

        public IncursionEndReason EndReason { get; set; }

        public required PlayerRes Player { get; set; }

        /// <summary>Inventário completo (todos os estágios), porque as sobras podem ser lapidadas.</summary>
        public required InventoryRes Inventory { get; set; }

        public required IncursionsStateRes Incursions { get; set; }

        public List<CollectionCardRes> Collection { get; set; } = [];

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];
    }

    /// <summary>Resposta de POST /shards/incursions/{id}/suggest: uma carga pronta para o send. Vazia se não der para vencer nem a primeira câmara.</summary>
    public record SuggestIncursionRes
    {
        public int Quartz { get; set; }

        public List<GemStackRes> Attackers { get; set; } = [];

        public List<GemStackRes> Defenders { get; set; } = [];
    }
}
