namespace Shards.Model.Req
{
    /// <summary>Body de POST /shards/veins/occupy: a mina, pelo código público do dono e pelo número dela.</summary>
    public record OccupyVeinReq
    {
        /// <summary>Texto, e não Guid, para um código inválido sair como VeinNotFound e não no ProblemDetails do ASP.NET.</summary>
        public string? OwnerId { get; set; }

        public int MineNumber { get; set; }
    }
}
