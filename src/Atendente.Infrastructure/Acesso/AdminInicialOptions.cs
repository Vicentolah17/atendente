namespace Atendente.Infrastructure.Acesso;

/// <summary>
/// O primeiro Admin, criado na inicialização quando ainda não existe nenhum. Em desenvolvimento,
/// vem dos user-secrets; em produção, de variáveis de ambiente. Depois de criado, pode sair da configuração.
/// </summary>
public sealed class AdminInicialOptions
{
    public const string Secao = "AdminInicial";

    public string? Email { get; init; }

    public string? Senha { get; init; }
}
