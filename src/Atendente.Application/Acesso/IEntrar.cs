namespace Atendente.Application.Acesso;

/// <summary>O login da API administrativa: e-mail e senha em troca de um token.</summary>
public interface IEntrar
{
    /// <returns>O token, ou null se o e-mail ou a senha não conferem (sem dizer qual dos dois).</returns>
    Task<TokenDeAcesso?> ExecutarAsync(string? email, string? senha, CancellationToken cancellationToken);
}
