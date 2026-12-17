using BaseModels;
using ClaudeService;
using InventoryModels.Res.Item;

namespace InventoryServices.Service
{
    /// <param name="Item">Nulo quando não houve sugestão aproveitável.</param>
    /// <param name="Response">Resposta crua e consumo, para o histórico e o log. Nulo quando a foto era inválida.</param>
    /// <param name="PhotoName">Arquivo guardado na pasta de identificações.</param>
    /// <param name="IdentificationId">Registro da tentativa no banco; zero quando nada foi registrado.</param>
    /// <param name="LimitReached">O usuário já usou as identificações das últimas 24 horas.</param>
    public record ItemIdentificationResult(ResItemIdentification? Item, ClaudeVisionResult? Response, string? PhotoName,
        int IdentificationId = 0, bool LimitReached = false);

    public interface IItemIdentificationService
    {
        Task<ItemIdentificationResult> IdentifyAsync(int uid, byte[] photo, CancellationToken cancellationToken = default);

        /// <summary>Liga a identificação ao item salvo e copia o que ficou cadastrado.</summary>
        Task<BaseResp> LinkItemAsync(int uid, int identificationId, int itemId);
    }
}
