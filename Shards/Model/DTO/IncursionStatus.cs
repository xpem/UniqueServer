using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    /// <summary>Situação de uma rota de incursão. Calculada pelas datas e pelo relógio (GameRules.StatusOf); não é gravada.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum IncursionStatus
    {
        /// <summary>Ainda não iniciada nesta semana.</summary>
        Available = 1,

        /// <summary>O golem está na rota.</summary>
        Running = 2,

        /// <summary>Terminou e espera a coleta. O golem segue ocupado até lá.</summary>
        Finished = 3,

        Collected = 4,

        /// <summary>Não iniciada e de semana passada.</summary>
        Expired = 5,
    }

    /// <summary>Por que a incursão termina.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum IncursionEndReason
    {
        /// <summary>Venceu todas as câmaras.</summary>
        Cleared = 1,

        /// <summary>Faltou quartzo para a câmara seguinte (custo fixo mais o contra-ataque).</summary>
        OutOfFuel = 2,

        /// <summary>Faltou ataque para derrubar a câmara seguinte.</summary>
        OutOfAttack = 3,

        /// <summary>O jogador chamou o golem de volta.</summary>
        Recalled = 4,
    }
}
