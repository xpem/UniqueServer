using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    /// <summary>
    /// O veio de uma mina: o que os outros jogadores mineram com energia. Fica fora de Mine para a mineração do visitante e a coleta do dono
    /// não disputarem o mesmo xmin. A recuperação e o fim da vaga são calculados na leitura (GameRules, região Veios).
    /// </summary>
    [Table("MineVein")]
    public class MineVeinDTO
    {
        public int Id { get; set; }

        public int MineId { get; set; }

        public MineDTO? Mine { get; set; }

        /// <summary>Tamanho do veio desta mina: o ritmo da recuperação e a reabertura dependem dele.</summary>
        public required int Capacity { get; set; }

        /// <summary>Nível da ampliação (0 = tamanho inicial). Limitado pela skill VeinCapacity do dono.</summary>
        public int Level { get; set; }

        /// <summary>Minerações que restavam em UpdatedAtUtc.</summary>
        public required int Remaining { get; set; }

        /// <summary>
        /// Início da contagem da recuperação. Com a mina ocupada, fica antes da última atividade pelo resto parcial que já tinha
        /// acumulado, e a contagem só vale a partir do fim da vaga.
        /// </summary>
        public required DateTime UpdatedAtUtc { get; set; }

        /// <summary>
        /// Quem ocupa a mina; nulo = livre. A vaga vencida continua gravada até alguém mexer na linha: use GameRules.IsVeinOccupied.
        /// Ao apagar o jogador o banco zera só esta coluna, então os campos abaixo não dizem nada quando ela é nula.
        /// </summary>
        public int? OccupantId { get; set; }

        public PlayerDTO? Occupant { get; set; }

        /// <summary>Minério fixado na ocupação: a troca de produção do dono só vale para o próximo visitante.</summary>
        public OreType? OccupantOre { get; set; }

        public DateTime? OccupiedAtUtc { get; set; }

        /// <summary>Nulo se o ocupante ainda não minerou.</summary>
        public DateTime? LastMinedAtUtc { get; set; }

        /// <summary>Taxa escolhida pelo dono, em %. Vale para o próximo visitante.</summary>
        public int FeePercent { get; set; }

        /// <summary>Taxa fixada na ocupação, como OccupantOre. Nula (vaga anterior à taxa) = 0.</summary>
        public int? OccupantFee { get; set; }

        /// <summary>
        /// Fração de minério ainda não cobrada, em centésimos (0 a 99). É da mina, e não do visitante: não zera quando ele sai, senão
        /// bastaria sair e voltar antes de completar 100 para nunca pagar.
        /// </summary>
        public int FeeProgress { get; set; }

        /// <summary>Minério da taxa, por tipo, à espera da coleta do dono. Trate como imutável, igual a Mine.StoredOres.</summary>
        public Dictionary<OreType, int> FeeOres { get; set; } = [];

        public uint Version { get; set; }
    }
}
