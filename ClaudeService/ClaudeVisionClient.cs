using System.Diagnostics;
using Anthropic;
using Anthropic.Models.Messages;

namespace ClaudeService;

public class ClaudeVisionClient(AnthropicClient client, ClaudeOptions options) : IClaudeVisionClient
{
    // inclui o raciocínio do modelo, que também conta como saída
    private const int MaxTokens = 2048;

    public async Task<ClaudeVisionResult> AskAboutImageAsync(ClaudeVisionRequest request, CancellationToken cancellationToken = default)
    {
        // conferida aqui, e não na inicialização, para a falta da chave afetar só quem usa o Claude
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException($"{ClaudeOptions.SectionName}:ApiKey não configurada.");

        MessageCreateParams parameters = new()
        {
            Model = options.Model,
            MaxTokens = MaxTokens,
            System = request.System,
            OutputConfig = new OutputConfig
            {
                Effort = Effort.Low,
                Format = new JsonOutputFormat { Schema = request.Schema },
            },
            Messages =
            [
                new UserMessageParam
                {
                    Content = new List<ContentBlockParam>
                    {
                        new ImageBlockParam
                        {
                            Source = new Base64ImageSource
                            {
                                Data = Convert.ToBase64String(request.Image),
                                MediaType = ToMediaType(request.MediaType),
                            },
                        },
                        new TextBlockParam { Text = request.Prompt },
                    },
                },
            ],
        };

        Stopwatch stopwatch = Stopwatch.StartNew();
        Message response = await client.Messages.Create(parameters, cancellationToken);
        stopwatch.Stop();

        string json = string.Concat(response.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text));
        string stopReason = response.StopReason?.Raw() ?? "";

        return new ClaudeVisionResult(
            json,
            stopReason == "end_turn",
            stopReason,
            options.Model,
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            stopwatch.Elapsed);
    }

    private static MediaType ToMediaType(string mediaType) => mediaType switch
    {
        "image/jpeg" => MediaType.ImageJpeg,
        "image/png" => MediaType.ImagePng,
        "image/webp" => MediaType.ImageWebP,
        _ => throw new ArgumentException($"Tipo de imagem não suportado: {mediaType}", nameof(mediaType)),
    };
}
