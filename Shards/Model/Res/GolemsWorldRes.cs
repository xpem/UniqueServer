using System.Text.Json.Serialization;
using Shards.Model.DTO;

namespace Shards.Model.Res
{
    /// <summary>O que um golem está fazendo. Um uso novo do golem entra aqui, com um bloco próprio em WorldGolemRes.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum GolemActivity
    {
        Incursion = 1,
    }

    /// <summary>
    /// Resposta de GET /shards/golems/world: os golens dos outros jogadores. Nunca traz ids internos, a carga nem o que ainda não
    /// aconteceu numa rota em andamento (o resultado já está gravado desde o envio).
    /// </summary>
    public record GolemsWorldRes
    {
        public DateTime ServerTimeUtc { get; set; }

        /// <summary>Em rota agora, do envio mais recente para o mais antigo.</summary>
        public List<WorldGolemRes> Active { get; set; } = [];

        /// <summary>Voltaram há pouco, do mais recente para o mais antigo. Quem está em rota não se repete aqui.</summary>
        public List<WorldGolemRes> Returned { get; set; } = [];
    }

    public record WorldGolemRes
    {
        public required WorldPlayerRes Player { get; set; }

        public GolemActivity Activity { get; set; }

        /// <summary>Preenchido quando Activity é Incursion.</summary>
        public WorldIncursionRes? Incursion { get; set; }
    }

    public record WorldPlayerRes
    {
        public Guid PublicId { get; set; }

        /// <summary>Apelido ou nome automático.</summary>
        public string Name { get; set; } = "";

        public int Level { get; set; }

        public bool IsBot { get; set; }
    }

    public record WorldIncursionRes
    {
        public int Route { get; set; }

        /// <summary>Nome da dificuldade (Light, Medium, Hard).</summary>
        public string Name { get; set; } = "";

        /// <summary>Total de câmaras da rota, não o de vencidas.</summary>
        public int ChamberCount { get; set; }

        /// <summary>Duração de cada câmara no envio, mesmo que a configuração tenha mudado depois.</summary>
        public int ChamberMinutes { get; set; }

        public DateTime SentAtUtc { get; set; }

        /// <summary>Nulo em rota: a hora da volta revelaria até onde o golem chega.</summary>
        public DateTime? ReturnedAtUtc { get; set; }

        /// <summary>Venceu todas as câmaras. Nulo em rota.</summary>
        public bool? RouteCleared { get; set; }

        /// <summary>Só as câmaras já vencidas pelo relógio.</summary>
        public List<WorldChamberRes> ChambersCleared { get; set; } = [];
    }

    public record WorldChamberRes
    {
        public int Number { get; set; }

        public OreType OreType { get; set; }

        public int Quantity { get; set; }
    }
}
