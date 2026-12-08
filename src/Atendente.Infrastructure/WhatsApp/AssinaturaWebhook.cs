using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.WhatsApp;

/// <summary>
/// Confere o header X-Hub-Signature-256 que a Meta envia em todo webhook:
/// "sha256=" seguido do HMAC SHA-256, em hexadecimal, do corpo bruto assinado com o AppSecret.
/// </summary>
public sealed class AssinaturaWebhook(IOptions<WhatsAppOptions> opcoes)
{
    public const string NomeDoHeader = "X-Hub-Signature-256";

    private const string Prefixo = "sha256=";

    public bool EhValida(ReadOnlySpan<byte> corpo, string? header)
    {
        if (header is null || !header.StartsWith(Prefixo, StringComparison.Ordinal))
        {
            return false;
        }

        Span<byte> assinaturaRecebida = stackalloc byte[HMACSHA256.HashSizeInBytes];
        var status = Convert.FromHexString(header.AsSpan(Prefixo.Length), assinaturaRecebida, out _, out var bytesEscritos);
        if (status != OperationStatus.Done || bytesEscritos != HMACSHA256.HashSizeInBytes)
        {
            return false;
        }

        Span<byte> assinaturaEsperada = stackalloc byte[HMACSHA256.HashSizeInBytes];
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(opcoes.Value.AppSecret), corpo, assinaturaEsperada);

        return CryptographicOperations.FixedTimeEquals(assinaturaRecebida, assinaturaEsperada);
    }
}
