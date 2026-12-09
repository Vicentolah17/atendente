using System.ComponentModel.DataAnnotations;

namespace Atendente.Infrastructure.Ia;

/// <summary>
/// Configuração do modelo de IA. Modelo e limite de tokens são o padrão da plataforma:
/// cada clínica pode pedir outro em cada chamada (PedidoLlm.Modelo e PedidoLlm.MaxTokens).
/// </summary>
public sealed class LlmOptions
{
    public const string Secao = "Llm";

    public const string ModeloPadrao = "claude-haiku-5-5";

    /// <summary>Chave da API da Anthropic. User-secrets em desenvolvimento, variável de ambiente em produção.</summary>
    [Required]
    public string ApiKey { get; init; } = string.Empty;

    [Required]
    public string Modelo { get; init; } = ModeloPadrao;

    /// <summary>
    /// Teto de tokens por resposta, contando o raciocínio do modelo. É uma trava de segurança:
    /// o tamanho da mensagem ao paciente é controlado pelo prompt. Baixo demais corta a resposta no meio.
    /// </summary>
    [Range(1, 128_000)]
    public int MaxTokens { get; init; } = 16_000;

    /// <summary>
    /// Esforço do raciocínio: low, medium, high, xhigh ou max. Vazio usa o padrão do modelo.
    /// Menos esforço responde mais rápido e gasta menos tokens.
    /// </summary>
    [RegularExpression("^(low|medium|high|xhigh|max)$", ErrorMessage = "Esforco deve ser low, medium, high, xhigh ou max.")]
    public string? Esforco { get; init; }

    /// <summary>Tempo máximo de cada tentativa.</summary>
    [Range(1, 600)]
    public int TimeoutSegundos { get; init; } = 120;

    /// <summary>
    /// Novas tentativas do SDK em erros passageiros (limite de uso, sobrecarga, rede), com espera crescente.
    /// Esgotadas, o worker da fila ainda tenta de novo mais tarde.
    /// </summary>
    [Range(0, 5)]
    public int Retentativas { get; init; } = 2;

    /// <summary>Endereço da API. Só muda em testes ou atrás de um proxy.</summary>
    [Required]
    [Url]
    public string EnderecoBase { get; init; } = "https://api.anthropic.com";
}
