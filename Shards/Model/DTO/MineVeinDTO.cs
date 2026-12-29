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

        public uint Version { get; set; }
    }
}
