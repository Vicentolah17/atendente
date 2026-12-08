namespace Atendente.Application.Tenancy;

/// <summary>
/// Alguém tentou usar dados de clínica sem dizer qual é a clínica.
/// É sempre um erro de programação: falhar alto é melhor do que ler dados de todas as clínicas.
/// </summary>
public sealed class TenantNaoDefinidoException()
    : InvalidOperationException("Nenhuma clínica foi definida neste escopo. Chame ITenantContext.Definir antes de acessar dados de clínica.");
