using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    /// <summary>
    /// Poções guardadas de um tipo. Uma linha por (jogador, tipo), que nasce na primeira criada e não some ao zerar:
    /// a existência dela é o que as missões leem.
    /// </summary>
    [Table("Potion")]
    public class PotionDTO
    {
        public int Id { get; set; }

        public required int PlayerId { get; set; }

        public required PotionType PotionType { get; set; }

        public int Quantity { get; set; }

        public uint Version { get; set; }
    }
}
