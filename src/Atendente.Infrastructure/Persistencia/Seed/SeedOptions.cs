namespace Atendente.Infrastructure.Persistencia.Seed;

/// <summary>Configuração do seed de desenvolvimento. Toda a seção "Seed" é opcional.</summary>
public sealed class SeedOptions
{
    public const string Secao = "Seed";

    /// <summary>
    /// Número de teste da Meta, ligado à clínica de estética para conversar com o agente pelo celular.
    /// Vem dos user-secrets; sem ele, as clínicas ficam só com números fictícios, que não enviam nada.
    /// </summary>
    public NumeroDeTesteOptions? NumeroDeTeste { get; init; }

    /// <summary>
    /// WhatsApp que recebe, como recepção da clínica de estética, o aviso das conversas transferidas.
    /// Vem dos user-secrets (é um número real); sem ele, a clínica fica sem aviso à recepção.
    /// </summary>
    public string? TelefoneDaRecepcao { get; init; }

    /// <summary>
    /// Senha dos usuários do papel Clinica das duas clínicas fictícias. Vem dos user-secrets;
    /// sem ela, as clínicas ficam sem usuário.
    /// </summary>
    public string? SenhaDosUsuariosDasClinicas { get; init; }
}

public sealed class NumeroDeTesteOptions
{
    public string? PhoneNumberId { get; init; }

    public string? WabaId { get; init; }

    public string? AccessToken { get; init; }
}
