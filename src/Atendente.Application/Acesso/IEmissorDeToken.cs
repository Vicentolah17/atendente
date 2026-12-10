using Atendente.Domain.Acesso;

namespace Atendente.Application.Acesso;

/// <summary>Emite o token de acesso à API administrativa para um usuário que acabou de entrar.</summary>
public interface IEmissorDeToken
{
    TokenDeAcesso Emitir(Usuario usuario);
}

public sealed record TokenDeAcesso(string Token, DateTimeOffset ExpiraEm);
