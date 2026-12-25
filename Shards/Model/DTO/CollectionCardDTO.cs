using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    /// <summary>
    /// Um acabamento obtido na coleção. Uma linha por (jogador, minério, estágio), criada por CollectionTracker na primeira vez que o
    /// jogador obtém o item. É a única fonte da coleção: o saldo do inventário não interfere nela.
    /// </summary>
    [Table("CollectionCard")]
    public class CollectionCardDTO
    {
        public int Id { get; set; }

        public required int PlayerId { get; set; }

        public required OreType OreType { get; set; }

        public ItemStage Stage { get; set; } = ItemStage.Raw;

        /// <summary>Quando foi obtido; nulo para o que o jogador já tinha antes de a coleção existir (data desconhecida).</summary>
        public DateTime? ObtainedAtUtc { get; set; }

        /// <summary>Quando o jogador abriu a carta depois de obter; nulo enquanto for novidade.</summary>
        public DateTime? SeenAtUtc { get; set; }

        /// <summary>Quando a recompensa foi resgatada; nulo se ainda não foi.</summary>
        public DateTime? ClaimedAtUtc { get; set; }

        public uint Version { get; set; }
    }
}
