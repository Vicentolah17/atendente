using System.Globalization;

namespace Atendente.Application.Agente;

/// <summary>
/// Datas, horas e valores no jeito brasileiro, sem depender da cultura instalada no servidor.
/// </summary>
internal static class Calendario
{
    private static readonly string[] DiasDaSemana =
        ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"];

    /// <summary>A semana como a clínica fala dela: começa na segunda.</summary>
    public static readonly DayOfWeek[] SemanaDaClinica =
    [
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    ];

    public static string NomeDoDia(DayOfWeek dia) => DiasDaSemana[(int)dia];

    public static string Hora(TimeOnly hora) => hora.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"quarta-feira, 09/12/2026".</summary>
    public static string Data(DateOnly data) =>
        $"{NomeDoDia(data.DayOfWeek)}, {data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

    /// <summary>"quarta-feira, 09/12/2026 às 14:30".</summary>
    public static string DataEHora(DateTimeOffset local) =>
        $"{NomeDoDia(local.DayOfWeek)}, {local.ToString("dd/MM/yyyy 'às' HH:mm", CultureInfo.InvariantCulture)}";

    /// <summary>"R$ 1.250,00": ponto no milhar e vírgula nos centavos.</summary>
    public static string Reais(decimal valor)
    {
        var invariante = valor.ToString("#,##0.00", CultureInfo.InvariantCulture);
        var brasileiro = invariante.Replace(',', '_').Replace('.', ',').Replace('_', '.');

        return $"R$ {brasileiro}";
    }
}
