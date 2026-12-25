namespace Shards.Model.Req
{
    /// <summary>Corpo de POST /shards/workshop/brew.</summary>
    public class BrewReq
    {
        /// <summary>Poção a criar: Mining, Explore ou Ancestral.</summary>
        public string? Type { get; set; }

        /// <summary>Quantas criar numa só chamada. Padrão 1; o máximo é o mesmo de Energy.MaxMinesPerRequest.</summary>
        public int? Times { get; set; }
    }
}
