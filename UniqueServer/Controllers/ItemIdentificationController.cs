using InventoryServices.Service;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace UniqueServer.Controllers
{
    /// <summary>Sugestão de cadastro a partir de uma foto. Não cria o item.</summary>
    [Route("Inventory/item/identify")]
    [ApiController]
    [EnableRateLimiting("fixed")]
    [Authorize]
    public class ItemIdentificationController(IItemIdentificationService identificationService,
        ILogger<ItemIdentificationController> logger) : BaseController
    {
        private const int MaxUploadBytes = 10 * 1024 * 1024;

        /// <summary>POST multipart/form-data com a foto no campo file1.</summary>
        [HttpPost]
        [RequestSizeLimit(MaxUploadBytes)]
        public async Task<IActionResult> Identify(IFormFile? file1, CancellationToken cancellationToken)
        {
            if (file1 is null || file1.Length == 0) return BadRequest("Envie uma imagem.");

            using MemoryStream photo = new();
            await file1.CopyToAsync(photo, cancellationToken);

            ItemIdentificationResult result;

            try
            {
                result = await identificationService.IdentifyAsync(Uid, photo.ToArray(), cancellationToken);
            }
            // quem chamou desistiu: não é falha da identificação
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Identificação por foto: falha para o usuário {UserId}", Uid);
                return StatusCode(StatusCodes.Status503ServiceUnavailable, "Identificação por foto indisponível no momento.");
            }

            if (result.LimitReached)
            {
                logger.LogWarning("Identificação por foto: limite atingido pelo usuário {UserId}", Uid);
                return StatusCode(StatusCodes.Status429TooManyRequests,
                    $"Limite de {ItemIdentificationService.DailyLimit} identificações em 24 horas atingido.");
            }

            if (result.Response is null) return BadRequest("Imagem em formato inválido.");

            // uma linha por chamada respondida pelo modelo: é o que se soma no Grafana para o custo
            logger.LogInformation("Identificação por foto: uso do usuário {UserId}, registro {IdentificationId}, modelo {Model}, " +
                "{InputTokens} tokens de entrada, {OutputTokens} de saída, {DurationMs} ms",
                Uid, result.IdentificationId, result.Response.Model, result.Response.InputTokens, result.Response.OutputTokens,
                (int)result.Response.Duration.TotalMilliseconds);

            if (result.Item is null)
            {
                logger.LogWarning("Identificação por foto: sem sugestão para o usuário {UserId}, registro {IdentificationId} ({StopReason})",
                    Uid, result.IdentificationId, result.Response.StopReason);
                return UnprocessableEntity("Não foi possível identificar o item.");
            }

            return Ok(result.Item);
        }

        /// <summary>Chamado depois de salvar o item, para guardar o que ficou de fato cadastrado.</summary>
        [HttpPut("{identificationId}/item/{itemId}")]
        public async Task<IActionResult> LinkItem(int identificationId, int itemId)
            => BuildResponse(await identificationService.LinkItemAsync(Uid, identificationId, itemId));
    }
}
