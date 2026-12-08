using Atendente.Application.Tenancy;

namespace Atendente.Infrastructure.Persistencia.Tenancy;

/// <summary>
/// Um DbContext que sabe a clínica do escopo. É o que o filtro global e o interceptor leem.
/// </summary>
public interface IContextoDeClinica
{
    ITenantContext Tenant { get; }

    /// <summary>
    /// A clínica atual, lida a cada consulta. Sem clínica definida lança
    /// <see cref="TenantNaoDefinidoException"/>, e a consulta não chega ao banco.
    /// </summary>
    Guid ClinicaIdAtual { get; }
}
