using System.ComponentModel.DataAnnotations;

namespace Atendente.Infrastructure.WhatsApp;

/// <summary>
/// Configuração do app da Meta, igual para todas as clínicas. O número e o token de envio
/// são de cada clínica e ficam no banco (tabela numeros_whatsapp, token criptografado).
/// </summary>
public sealed class WhatsAppOptions
{
    public const string Secao = "WhatsApp";

    /// <summary>Token combinado com a Meta para confirmar o cadastro do webhook.</summary>
    [Required]
    public string VerifyToken { get; init; } = string.Empty;

    /// <summary>Segredo do app da Meta, usado para validar a assinatura de cada webhook.</summary>
    [Required]
    public string AppSecret { get; init; } = string.Empty;

    [Required]
    [RegularExpression(@"^v\d+\.\d+$", ErrorMessage = "GraphApiVersion deve seguir o formato v26.0.")]
    public string GraphApiVersion { get; init; } = string.Empty;
}
