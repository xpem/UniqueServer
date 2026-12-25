using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    /// <summary>Poções da oficina. As receitas ficam em <c>Shards:Balance:Potions</c>. Os valores são gravados no banco: não renumerar.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum PotionType
    {
        /// <summary>Recupera energia normal (mineração).</summary>
        Mining = 1,

        /// <summary>Recupera energia de exploração.</summary>
        Explore = 2,

        /// <summary>Elixir Ancestral: recupera as duas barras e gasta o uso do dia das duas.</summary>
        Ancestral = 3,
    }
}
