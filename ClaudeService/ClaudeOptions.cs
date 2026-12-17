namespace ClaudeService;

/// <summary>Configuração da API do Claude, lida da seção "Anthropic".</summary>
public class ClaudeOptions
{
    public const string SectionName = "Anthropic";

    /// <summary>Fica fora do repositório: appsettings.Development.json ou a variável Anthropic__ApiKey.</summary>
    public string? ApiKey { get; set; }

    public string Model { get; set; } = "claude-haiku-5-5";
}
