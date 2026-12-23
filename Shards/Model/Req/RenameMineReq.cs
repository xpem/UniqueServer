namespace Shards.Model.Req
{
    public record RenameMineReq
    {
        /// <summary>Novo nome da mina. Sem [MaxLength] de propósito: a regra é validada no service, para o erro sair como InvalidMineName.</summary>
        public string? Name { get; set; }
    }
}
