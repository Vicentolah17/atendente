using Microsoft.AspNetCore.DataProtection;

namespace Atendente.Infrastructure.WhatsApp;

/// <summary>
/// Criptografa e descriptografa o token da Cloud API de cada clínica com o ASP.NET Data Protection.
/// No banco só fica o texto criptografado; quem vazar o banco sem as chaves não consegue usar os tokens.
/// </summary>
public sealed class ProtetorDeToken(IDataProtectionProvider provedor)
{
    // O "propósito" separa este uso de outros: um texto protegido aqui não abre em outro lugar.
    private readonly IDataProtector _protetor = provedor.CreateProtector("Atendente.WhatsApp.TokenDaClinica.v1");

    public string Proteger(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return _protetor.Protect(token);
    }

    /// <exception cref="System.Security.Cryptography.CryptographicException">
    /// O texto foi alterado ou as chaves que o protegeram se perderam.
    /// </exception>
    public string Revelar(string tokenCriptografado) => _protetor.Unprotect(tokenCriptografado);
}
