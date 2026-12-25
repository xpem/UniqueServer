using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    /// <summary>Tarefas básicas diárias. Os valores são gravados no banco: não renumerar.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum DailyMissionType
    {
        /// <summary>Entre no jogo: concluída na criação das diárias do dia.</summary>
        Login = 1,
        Energy = 2,
        Cart = 3,
        Quartz = 4,
        Gems = 5,
        Polish = 6,
        Facet = 7,

        /// <summary>Extraia de depósitos: só entra no sorteio com um depósito derrubado e estoque para a meta.</summary>
        Explore = 8,

        /// <summary>Crie uma poção: só entra no sorteio com a skill Alchemy e gemas para uma receita liberada.</summary>
        Brew = 9,
    }
}
