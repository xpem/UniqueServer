using System.Text.Json.Serialization;

namespace Shards.Model.DTO
{
    /// <summary>
    /// Elemento de um minério: o chacra a que ele pertence. Quem vence quem (e por quanto) está na matriz de efetividade <c>Combat.Effectiveness</c>.
    /// Neutral é só do quartzo (a moeda): todo outro minério tem um elemento. Um elemento novo entra junto do minério que o introduz.
    /// Os chacras formam uma coluna de 7 (1 Root, 2 Flow, 3 Sun, 4 Heart, 5 Voice, 6 Vision, 7 Crown) e cada um vence os três
    /// acima dele, voltando à base depois do topo. O número do enum é só o valor gravado no banco, não a posição na coluna.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum Element
    {
        Neutral = 0,
        /// <summary>Raiz (chacra básico, posição 1).</summary>
        Root = 1,

        /// <summary>Visão (chacra frontal, posição 6).</summary>
        Vision = 2,

        /// <summary>Coração (chacra cardíaco, posição 4).</summary>
        Heart = 3,

        /// <summary>Coroa (chacra coronário, posição 7).</summary>
        Crown = 4,

        /// <summary>Fluxo (chacra sacral, posição 2).</summary>
        Flow = 5,

        /// <summary>Sol (chacra do plexo solar, posição 3).</summary>
        Sun = 6,

        /// <summary>Voz (chacra laríngeo, posição 5).</summary>
        Voice = 7,
    }
}
