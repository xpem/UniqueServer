using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum SkillType
    {
        DoubleDrop = 1,
        MineSlots = 2,
        CartCapacity = 3,

        /// <summary>Oficina de Lapidação: cada nível libera um estágio (1 = polido, 2 = facetado).</summary>
        Workshop = 4,

        /// <summary>Depósitos (minas finitas): cada nível libera os minérios de uma raridade a mais nas ofertas semanais.</summary>
        Deposits = 5,
    }
}
