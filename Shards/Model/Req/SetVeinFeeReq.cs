namespace Shards.Model.Req
{
    /// <summary>Body de POST /shards/mines/{mineNumber}/vein-fee.</summary>
    public record SetVeinFeeReq
    {
        /// <summary>De 0 ao teto do jogo (maxVeinFeePercent). Ausente é InvalidVeinFee, para um body errado não zerar a taxa.</summary>
        public int? FeePercent { get; set; }
    }
}
