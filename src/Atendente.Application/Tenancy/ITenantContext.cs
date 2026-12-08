namespace Atendente.Application.Tenancy;

/// <summary>
/// Qual clínica (tenant) está sendo atendida no escopo atual: uma requisição ou uma mensagem do worker.
/// Toda leitura e gravação de dados de clínica passa por aqui.
/// </summary>
public interface ITenantContext
{
    /// <summary>Indica se a clínica já foi definida neste escopo.</summary>
    bool EstaDefinido { get; }

    /// <summary>A clínica do escopo atual.</summary>
    /// <exception cref="TenantNaoDefinidoException">Nenhuma clínica foi definida neste escopo.</exception>
    Guid ClinicaId { get; }

    /// <summary>
    /// Define a clínica do escopo. Só pode ser feito uma vez: trocar de clínica no meio do
    /// escopo misturaria dados de duas clínicas.
    /// </summary>
    void Definir(Guid clinicaId);
}
