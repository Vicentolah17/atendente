using Atendente.Domain.Uso;

namespace Atendente.Application.Uso;

/// <summary>
/// Soma um incremento ao uso do mês da clínica do escopo, gravando na hora, fora do SaveChanges.
/// O mês é o do instante no fuso da clínica.
/// </summary>
public interface IRegistroDeUso
{
    Task SomarAsync(IncrementoDeUso incremento, DateTimeOffset agora, CancellationToken cancellationToken);
}
