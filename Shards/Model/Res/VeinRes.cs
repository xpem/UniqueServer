using Shards.Model.DTO;

namespace Shards.Model.Res
{
    /// <summary>Resposta de GET /shards/veins. Nunca traz ids internos nem o nome da mina, que só o dono vê.</summary>
    public record VeinsRes
    {
        public DateTime ServerTimeUtc { get; set; }

        /// <summary>A mina que o jogador ocupa; nula se nenhuma.</summary>
        public VeinRes? Current { get; set; }

        /// <summary>As minas que ele pode ocupar, do veio mais cheio para o mais vazio e, no empate, da menor taxa (com sort=fee, o contrário).</summary>
        public List<AvailableVeinRes> Available { get; set; } = [];

        /// <summary>A mina abandonada; nula enquanto ela está fechada para o jogador. O filtro de minério não muda isso.</summary>
        public AbandonedMineRes? AbandonedMine { get; set; }
    }

    public record AvailableVeinRes
    {
        public required WorldPlayerRes Owner { get; set; }

        public int MineNumber { get; set; }

        public OreType OreType { get; set; }

        /// <summary>Minerações que restam no veio.</summary>
        public int Remaining { get; set; }

        public int Capacity { get; set; }

        /// <summary>A taxa do dono, em % do minério base; na mina ocupada, a que foi fixada na ocupação.</summary>
        public int FeePercent { get; set; }
    }

    /// <summary>A mina que o jogador ocupa. OreType é o minério fixado na ocupação.</summary>
    public record VeinRes : AvailableVeinRes
    {
        public DateTime OccupiedAtUtc { get; set; }

        /// <summary>Quando a vaga termina se ele não minerar mais.</summary>
        public DateTime ExpiresAtUtc { get; set; }
    }

    public record AbandonedMineRes
    {
        public OreType OreType { get; set; }
    }

    /// <summary>O veio de uma mina do próprio jogador.</summary>
    public record OwnVeinRes
    {
        public int Remaining { get; set; }

        public int Capacity { get; set; }

        /// <summary>Nível da ampliação (0 = tamanho inicial).</summary>
        public int Level { get; set; }

        /// <summary>A taxa escolhida. Quem já estava na mina continua com a que valia quando entrou.</summary>
        public int FeePercent { get; set; }

        /// <summary>Minério da taxa a receber na próxima coleta; fica fora do vagonete.</summary>
        public List<OreAmountRes> Fee { get; set; } = [];

        /// <summary>Quem está minerando nela agora; nulo se ninguém.</summary>
        public WorldPlayerRes? Occupant { get; set; }
    }

    /// <summary>Resposta de POST /shards/veins/occupy.</summary>
    public record OccupyVeinRes
    {
        public required VeinRes Current { get; set; }
    }

    /// <summary>Resposta de POST /shards/veins/mine e de POST /shards/veins/abandoned/mine.</summary>
    public record MineVeinRes
    {
        /// <summary>Minerações feitas; menor que times quando o veio acaba antes.</summary>
        public int Mined { get; set; }

        /// <summary>O veio acabou e a vaga foi liberada.</summary>
        public bool Depleted { get; set; }

        /// <summary>O que entrou no inventário, já sem a taxa.</summary>
        public List<OreAmountRes> Drops { get; set; } = [];

        /// <summary>O que foi para o dono da mina; vazio se nada.</summary>
        public List<OreAmountRes> Fee { get; set; } = [];

        /// <summary>Quantas das minerações renderam drop duplo (skill DoubleDrop).</summary>
        public int DoubleDrops { get; set; }

        public int XpGained { get; set; }

        public bool LevelUp { get; set; }

        public required PlayerRes Player { get; set; }

        /// <summary>A ocupação depois da mineração; nula se o veio acabou ou se foi na mina abandonada.</summary>
        public VeinRes? Current { get; set; }

        public List<OreAmountRes> Inventory { get; set; } = [];

        /// <summary>Missões que mudaram nesta ação.</summary>
        public List<MissionRes> Missions { get; set; } = [];

        /// <summary>Missões diárias que mudaram nesta ação.</summary>
        public List<DailyMissionRes> DailyMissions { get; set; } = [];
    }
}
