namespace Shards.Model.Req
{
    public record SetNicknameReq
    {
        /// <summary>Novo apelido; nulo ou vazio volta ao nome automático. Sem [MaxLength] de propósito: o erro deve sair como InvalidNickname.</summary>
        public string? Nickname { get; set; }
    }
}
