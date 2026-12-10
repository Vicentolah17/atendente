using Atendente.Domain.Uso;

namespace Atendente.Domain.Tests.Uso;

public class UsoMensalTests
{
    [Theory]
    [InlineData("2026-12-09T14:30:00-03:00", "2026-12-01")]
    [InlineData("2026-11-30T23:59:59-03:00", "2026-11-01")]
    [InlineData("2027-01-01T00:00:00-03:00", "2027-01-01")]
    public void MesDe_HorarioLocal_PrimeiroDiaDoMes(string horarioLocal, string esperado)
    {
        Assert.Equal(DateOnly.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), UsoMensal.MesDe(DateTimeOffset.Parse(horarioLocal, System.Globalization.CultureInfo.InvariantCulture)));
    }
}
