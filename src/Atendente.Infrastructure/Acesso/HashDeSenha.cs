using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Microsoft.AspNetCore.Identity;

namespace Atendente.Infrastructure.Acesso;

/// <summary>
/// O hash de senha do ASP.NET Core Identity (PBKDF2 com sal aleatório). O formato guarda o
/// algoritmo e as iterações, então senhas antigas continuam conferindo quando os padrões sobem.
/// </summary>
internal sealed class HashDeSenha : IHashDeSenha
{
    private readonly PasswordHasher<Usuario> _hasher = new();

    public string Gerar(string senha)
    {
        ArgumentException.ThrowIfNullOrEmpty(senha);
        return _hasher.HashPassword(null!, senha);
    }

    public ConferenciaDaSenha Conferir(string senhaHash, string senha)
    {
        ArgumentNullException.ThrowIfNull(senhaHash);
        ArgumentNullException.ThrowIfNull(senha);

        // Hash corrompido é tratado como senha errada, sem derrubar o login.
        PasswordVerificationResult resultado;
        try
        {
            resultado = _hasher.VerifyHashedPassword(null!, senhaHash, senha);
        }
        catch (FormatException)
        {
            return ConferenciaDaSenha.Errada;
        }

        return resultado switch
        {
            PasswordVerificationResult.Success => ConferenciaDaSenha.Certa,
            PasswordVerificationResult.SuccessRehashNeeded => ConferenciaDaSenha.CertaComHashAntigo,
            _ => ConferenciaDaSenha.Errada,
        };
    }
}
