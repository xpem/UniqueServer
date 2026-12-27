using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum OreType
    {
        /// <summary>Quartzo: o minério comum da mina inicial e moeda básica do jogo.</summary>
        Quartz = 1,

        // 2 e 3 ficam sem uso (eram Silver e Gold): os valores das gemas não mudam para não alterar dados já gravados
        Ruby = 4,
        Sapphire = 5,
        Emerald = 6,

        /// <summary>Ametista: minério exclusivo dos depósitos (minas finitas). Não é produzida por minas comuns.</summary>
        Amethyst = 7,

        /// <summary>Ouropigmento: exclusivo dos depósitos (raridade 3).</summary>
        Orpiment = 8,

        /// <summary>Jaspe: exclusivo dos depósitos (raridade 1).</summary>
        Jasper = 9,

        /// <summary>Aragonita: exclusivo dos depósitos (raridade 2).</summary>
        Aragonite = 10,

        /// <summary>Turquesa: exclusivo das incursões (raridade 2). Introduz o chacra da Voz.</summary>
        Turquoise = 11,

        /// <summary>Ágata: exclusivo das incursões (raridade 1).</summary>
        Agate = 12,

        /// <summary>Citrino: exclusivo das incursões (raridade 3).</summary>
        Citrine = 13,
    }
}
