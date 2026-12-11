using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Uso;

/// <summary>
/// Quanto a clínica gastou com a IA num dia, no fuso dela. Serve para conferir o limite de gasto
/// diário antes de chamar a IA; o relatório usa o <see cref="UsoMensal"/>.
/// </summary>
/// <remarks>Uma linha por clínica e dia. Como no uso mensal, a soma é feita pelo banco numa operação só.</remarks>
public sealed class GastoDiario : IPertenceAClinica
{
    public Guid Id { get; private set; }

    public Guid ClinicaId { get; private set; }

    /// <summary>O dia, no fuso da clínica.</summary>
    public DateOnly Dia { get; private set; }

    /// <summary>Custo estimado da IA, em dólares, pelos preços configurados na hora de cada chamada.</summary>
    public decimal CustoEstimadoIaUsd { get; private set; }

    public DateTimeOffset CriadoEm { get; private set; }

    public DateTimeOffset AtualizadoEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private GastoDiario()
    {
    }

    /// <summary>O dia de um instante já convertido para o fuso da clínica.</summary>
    public static DateOnly DiaDe(DateTimeOffset horarioLocal) => DateOnly.FromDateTime(horarioLocal.DateTime);
}
