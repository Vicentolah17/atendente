using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Api.Autenticacao;

/// <summary>
/// Configuração do JWT da API administrativa. A chave de assinatura é obrigatória e vem dos
/// user-secrets em desenvolvimento e de variável de ambiente em produção.
/// </summary>
public sealed class AutenticacaoOptions
{
    public const string Secao = "Autenticacao";

    /// <summary>Chave do HMAC-SHA256 que assina os tokens. Pelo menos 32 caracteres aleatórios.</summary>
    [Required]
    [MinLength(32)]
    public string ChaveDeAssinatura { get; init; } = string.Empty;

    [Required]
    public string Emissor { get; init; } = "atendente";

    [Required]
    public string Audiencia { get; init; } = "atendente-admin";

    /// <summary>Validade do token. Passou disso, é preciso entrar de novo.</summary>
    [Range(typeof(TimeSpan), "00:05:00", "12:00:00")]
    public TimeSpan DuracaoDoToken { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Tentativas de login por minuto, por IP: freia quem tenta adivinhar senhas.</summary>
    [Range(1, 1_000)]
    public int TentativasDeLoginPorMinuto { get; init; } = 10;
}

[OptionsValidator]
internal sealed partial class AutenticacaoOptionsValidator : IValidateOptions<AutenticacaoOptions>;
