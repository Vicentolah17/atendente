namespace Atendente.Domain.Acesso;

/// <summary>O que um usuário da API administrativa pode fazer.</summary>
public enum Papel
{
    /// <summary>O operador do sistema: cadastra clínicas e enxerga todas.</summary>
    Admin,

    /// <summary>A equipe de uma clínica: enxerga só os dados dela.</summary>
    Clinica,
}
