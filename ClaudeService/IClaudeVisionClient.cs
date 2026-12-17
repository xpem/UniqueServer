using System.Text.Json;

namespace ClaudeService;

/// <summary>Uma pergunta sobre uma imagem, com a resposta obrigatoriamente no formato do schema.</summary>
public record ClaudeVisionRequest(
    string System,
    string Prompt,
    byte[] Image,
    string MediaType,
    IReadOnlyDictionary<string, JsonElement> Schema);

/// <summary>Resposta do modelo e o consumo da chamada, para log e histórico.</summary>
/// <param name="Json">Texto da resposta; só segue o schema quando <paramref name="Completed"/> é verdadeiro.</param>
/// <param name="Completed">Falso quando o modelo recusou ou a resposta foi cortada.</param>
public record ClaudeVisionResult(
    string Json,
    bool Completed,
    string StopReason,
    string Model,
    long InputTokens,
    long OutputTokens,
    TimeSpan Duration);

public interface IClaudeVisionClient
{
    Task<ClaudeVisionResult> AskAboutImageAsync(ClaudeVisionRequest request, CancellationToken cancellationToken = default);
}
