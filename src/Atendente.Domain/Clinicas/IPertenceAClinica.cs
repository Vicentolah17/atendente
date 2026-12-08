namespace Atendente.Domain.Clinicas;

/// <summary>
/// Marca as entidades que pertencem a uma clínica (dados de tenant).
/// A Infrastructure usa essa marca para filtrar toda consulta pela clínica atual
/// e para impedir que um registro seja gravado na clínica errada.
/// </summary>
public interface IPertenceAClinica
{
    Guid ClinicaId { get; }
}
