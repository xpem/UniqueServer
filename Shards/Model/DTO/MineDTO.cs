using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    [Table("Mine")]
    public class MineDTO
    {
        public int Id { get; set; }

        public required int PlayerId { get; set; }

        public PlayerDTO? Owner { get; set; }

        /// <summary>O veio da mina; nulo quando a consulta não o carregou ou a mina ainda não tem a linha (ver PlayerService).</summary>
        public MineVeinDTO? Vein { get; set; }

        /// <summary>1 = mina inicial, 2 = segunda mina...</summary>
        public required int MineNumber { get; set; }

        public const int NameMaxLength = 20;

        /// <summary>Nome dado pelo jogador; nulo = sem nome próprio (o cliente mostra "Mina N").</summary>
        public string? Name { get; set; }

        public required DateTime CreatedAt { get; set; }

        public int CartCapacity { get; set; } = 100;

        /// <summary>Nível da melhoria do vagonete (0 = capacidade inicial). Sobe com POST upgrade-cart; limitado pela skill CartCapacity.</summary>
        public int CartLevel { get; set; }

        public required DateTime LastCartCollectionUtc { get; set; }

        /// <summary>Auto-mineração: 0.33 = ~1 minério a cada 3 minutos.</summary>
        public double OresPerMinute { get; set; } = 0.33;

        /// <summary>Minério em que a mina se especializa. Quartzo por padrão; mudar custa minério (ver Productions).</summary>
        public OreType ProductionType { get; set; } = OreType.Quartz;

        /// <summary>
        /// Minério da mineração ativa guardado no vagonete, por tipo, aguardando a coleta. Dividem o teto de CartCapacity com a produção automática.
        /// Trate como imutável: para mudar, atribua um novo dicionário (o EF só detecta a troca da instância).
        /// </summary>
        public Dictionary<OreType, int> StoredOres { get; set; } = [];

        /// <summary>Total de minérios guardados da mineração ativa.</summary>
        [NotMapped]
        public int StoredAmount => StoredOres.Values.Sum();

        public uint Version { get; set; }
    }
}
