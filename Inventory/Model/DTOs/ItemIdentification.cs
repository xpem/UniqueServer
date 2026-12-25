using BaseModels;
using System.ComponentModel.DataAnnotations;

namespace Inventory.Model.DTOs
{
    /// <summary>
    /// Uma tentativa de identificação por foto: o que o modelo respondeu e, quando o item é salvo,
    /// o que a pessoa de fato cadastrou. Serve de histórico, custo e material de teste.
    /// </summary>
    public class ItemIdentification : BaseModel
    {
        public required int UserId { get; set; }

        /// <summary>Arquivo na pasta de identificações.</summary>
        [MaxLength(40)]
        public required string PhotoName { get; set; }

        [MaxLength(60)]
        public string? Model { get; set; }

        /// <summary>Texto como o modelo devolveu. Não é jsonb porque uma resposta cortada não é um JSON válido.</summary>
        public string? ResponseJson { get; set; }

        [MaxLength(30)]
        public string? StopReason { get; set; }

        public long InputTokens { get; set; }

        public long OutputTokens { get; set; }

        public int DurationMs { get; set; }

        [MaxLength(500)]
        public string? Error { get; set; }

        /// <summary>Item criado a partir desta sugestão. Sem chave estrangeira: o registro sobrevive ao item.</summary>
        public int? ItemId { get; set; }

        [MaxLength(250)]
        public string? FinalName { get; set; }

        [MaxLength(350)]
        public string? FinalTechnicalDescription { get; set; }

        public int? FinalCategoryId { get; set; }

        public int? FinalSubCategoryId { get; set; }
    }
}
