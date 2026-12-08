using System.ComponentModel.DataAnnotations;

namespace Atendente.Infrastructure.WhatsApp;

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
    public string AccessToken { get; init; } = string.Empty;

    [Required]
    [RegularExpression(@"^\d+$", ErrorMessage = "PhoneNumberId deve conter só dígitos.")]
    public string PhoneNumberId { get; init; } = string.Empty;

    [Required]
    [RegularExpression(@"^v\d+\.\d+$", ErrorMessage = "GraphApiVersion deve seguir o formato v26.0.")]
    public string GraphApiVersion { get; init; } = string.Empty;
}
