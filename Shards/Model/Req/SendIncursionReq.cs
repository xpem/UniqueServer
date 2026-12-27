namespace Shards.Model.Req
{
    /// <summary>Body de POST /shards/incursions/{id}/send: a carga do golem.</summary>
    public record SendIncursionReq
    {
        /// <summary>Quartzo levado. Paga o custo de cada câmara e o contra-ataque não absorvido; não ocupa espaço.</summary>
        public int Quartz { get; set; }

        /// <summary>Gemas lapidadas de ataque. Em cada câmara saem primeiro as de maior vantagem; no empate, a ordem da lista.</summary>
        public List<GemStackReq>? Attackers { get; set; }

        /// <summary>Gemas lapidadas de defesa (opcional), com a mesma regra de ordem.</summary>
        public List<GemStackReq>? Defenders { get; set; }

        /// <summary>Verdadeiro: calcula tudo sem gravar nada.</summary>
        public bool Preview { get; set; }
    }
}
