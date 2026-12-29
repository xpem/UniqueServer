namespace Shards.Model.Res
{
    /// <summary>Resposta de POST /shards/player/nickname.</summary>
    public record SetNicknameRes
    {
        public required PlayerRes Player { get; set; }
    }
}
