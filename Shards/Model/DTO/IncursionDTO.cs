using System.ComponentModel.DataAnnotations.Schema;

namespace Shards.Model.DTO
{
    /// <summary>
    /// Uma rota de incursão do golem oferecida a um jogador numa semana. Única por (jogador, semana, rota).
    /// As câmaras são sorteadas quando a rota nasce e não mudam mais.
    /// </summary>
    [Table("Incursion")]
    public class IncursionDTO
    {
        public int Id { get; set; }

        public required int PlayerId { get; set; }

        /// <summary>Dia de início da semana do jogo em que a rota nasceu (a mesma virada dos depósitos).</summary>
        public required DateOnly WeekStart { get; set; }

        /// <summary>Número da rota (Incursions.Routes[].Route): define a dificuldade.</summary>
        public required int Route { get; set; }

        public required DateTime CreatedAt { get; set; }

        /// <summary>Quando o golem saiu; nulo enquanto a rota não foi iniciada.</summary>
        public DateTime? SentAtUtc { get; set; }

        /// <summary>Quando o golem termina (ou foi chamado de volta).</summary>
        public DateTime? EndsAtUtc { get; set; }

        public DateTime? CollectedAtUtc { get; set; }

        /// <summary>Por que a incursão termina. Já se sabe no envio, porque o resultado é calculado ali.</summary>
        public IncursionEndReason? EndReason { get; set; }

        /// <summary>Câmaras que o golem vence, decididas no envio; a volta antecipada reduz às já concluídas. Nunca é apagado.</summary>
        public int ChambersCleared { get; set; }

        /// <summary>Quartzo que saiu do inventário no envio.</summary>
        public int Quartz { get; set; }

        /// <summary>XP por câmara vigente no envio, para a configuração não mudar uma incursão em andamento.</summary>
        public int XpPerChamber { get; set; }

        public List<IncursionChamberDTO> Chambers { get; set; } = [];

        /// <summary>As gemas levadas, separadas pela câmara em que são gastas.</summary>
        public List<IncursionGemDTO> Gems { get; set; } = [];

        public uint Version { get; set; }
    }

    /// <summary>Uma câmara da rota. O minério define o chacra e o prêmio; a defesa é o que o golem precisa derrubar.</summary>
    [Table("IncursionChamber")]
    public class IncursionChamberDTO
    {
        public int Id { get; set; }

        public int IncursionId { get; set; }

        /// <summary>Posição na rota, de 1 a N.</summary>
        public required int Number { get; set; }

        public required OreType Ore { get; set; }

        public required int Defense { get; set; }

        /// <summary>Unidades brutas do minério que a câmara paga. Gravado no sorteio, para a configuração não mudar o que já foi mostrado.</summary>
        public required int Reward { get; set; }

        /// <summary>Quartzo do custo fixo, calculado no envio. Zero nas câmaras que o golem não alcança.</summary>
        public int Fuel { get; set; }

        /// <summary>Quartzo do contra-ataque não absorvido, calculado no envio.</summary>
        public int CounterFuel { get; set; }

        /// <summary>Quando o golem termina a câmara, se não for chamado antes; nulo nas que ele não alcança.</summary>
        public DateTime? EndsAtUtc { get; set; }

        public uint Version { get; set; }
    }

    /// <summary>Gemas da carga do golem. O que não é gasto volta na coleta.</summary>
    [Table("IncursionGem")]
    public class IncursionGemDTO
    {
        public int Id { get; set; }

        public int IncursionId { get; set; }

        /// <summary>Número da câmara em que as gemas são gastas; 0 para as que sobram.</summary>
        public required int Chamber { get; set; }

        public required OreType Ore { get; set; }

        public required ItemStage Stage { get; set; }

        public required int Quantity { get; set; }

        public uint Version { get; set; }
    }
}
