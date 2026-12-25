namespace Inventory.Model.Res.Item
{
    /// <summary>Sugestão de cadastro feita a partir de uma foto. A pessoa revisa antes de salvar.</summary>
    public record ResItemIdentification
    {
        /// <summary>Número do registro, para ligar ao item depois de salvo.</summary>
        public int IdentificationId { get; init; }

        public required string Name { get; init; }

        public string? TechnicalDescription { get; init; }

        public int? CategoryId { get; init; }

        public int? SubCategoryId { get; init; }

        /// <summary>alta, media ou baixa</summary>
        public required string Confidence { get; init; }

        public List<string> Doubts { get; init; } = [];
    }
}
