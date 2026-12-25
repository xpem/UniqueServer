using Shards.Model.DTO;

namespace Shards.Model.Res
{
    /// <summary>A carta de um minério na coleção. Vem uma por minério que não é moeda, inclusive os que o jogador ainda não tem.</summary>
    public record CollectionCardRes
    {
        public OreType OreType { get; set; }

        /// <summary>Raw sempre; os estágios da oficina só se o minério pode ser lapidado.</summary>
        public List<CollectionStageRes> Stages { get; set; } = [];
    }

    public record CollectionStageRes
    {
        public ItemStage Stage { get; set; }

        /// <summary>O jogador já obteve este item. Não volta a falso, mesmo depois de gastar tudo.</summary>
        public bool Obtained { get; set; }

        /// <summary>Quando obteve; nulo se ainda não obteve ou se já o tinha antes de a coleção existir.</summary>
        public DateTime? ObtainedAtUtc { get; set; }

        /// <summary>O jogador já abriu a carta depois de obter. Obtido e não visto = novidade.</summary>
        public bool Seen { get; set; }

        public bool Claimed { get; set; }

        public required MissionRewardRes Reward { get; set; }
    }

    /// <summary>Resposta de POST /shards/collection/{oreType}/{stage}/claim.</summary>
    public record CollectionClaimRes
    {
        public required MissionRewardRes Rewards { get; set; }

        public bool LevelUp { get; set; }

        public required PlayerRes Player { get; set; }

        public List<OreAmountRes> Inventory { get; set; } = [];

        public List<CollectionCardRes> Collection { get; set; } = [];
    }
}
