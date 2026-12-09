using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Tests.Clinicas;

public class HorarioFuncionamentoTests
{
    private static readonly TimeOnly Oito = new(8, 0);
    private static readonly TimeOnly Meio = new(12, 0);

    [Fact]
    public void Criar_DadosValidos_GuardaDiaEFaixa()
    {
        var horario = HorarioFuncionamento.Criar(DayOfWeek.Monday, Oito, Meio);

        Assert.Equal(DayOfWeek.Monday, horario.DiaDaSemana);
        Assert.Equal(Oito, horario.Abertura);
        Assert.Equal(Meio, horario.Fechamento);
    }

    [Theory]
    [InlineData(12, 0, 8, 0)]
    [InlineData(8, 0, 8, 0)]
    public void Criar_AberturaDepoisOuIgualAoFechamento_LancaArgumentException(int horaAbertura, int minutoAbertura, int horaFechamento, int minutoFechamento)
    {
        Assert.Throws<ArgumentException>(() => HorarioFuncionamento.Criar(
            DayOfWeek.Monday,
            new TimeOnly(horaAbertura, minutoAbertura),
            new TimeOnly(horaFechamento, minutoFechamento)));
    }

    [Fact]
    public void Criar_DiaDaSemanaInvalido_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HorarioFuncionamento.Criar((DayOfWeek)7, Oito, Meio));
    }

    [Theory]
    [InlineData(DayOfWeek.Monday, 8, 0, true)]
    [InlineData(DayOfWeek.Monday, 11, 59, true)]
    [InlineData(DayOfWeek.Monday, 12, 0, false)]
    [InlineData(DayOfWeek.Monday, 7, 59, false)]
    [InlineData(DayOfWeek.Tuesday, 9, 0, false)]
    public void Contem_DiaEHorario_DizSeEstaDentroDaFaixa(DayOfWeek dia, int hora, int minuto, bool esperado)
    {
        var horario = HorarioFuncionamento.Criar(DayOfWeek.Monday, Oito, Meio);

        Assert.Equal(esperado, horario.Contem(dia, new TimeOnly(hora, minuto)));
    }

    [Fact]
    public void Alterar_NovaFaixa_SubstituiAAnterior()
    {
        var horario = HorarioFuncionamento.Criar(DayOfWeek.Monday, Oito, Meio);

        horario.Alterar(DayOfWeek.Saturday, new TimeOnly(9, 0), new TimeOnly(13, 0));

        Assert.Equal(DayOfWeek.Saturday, horario.DiaDaSemana);
        Assert.Equal(new TimeOnly(9, 0), horario.Abertura);
        Assert.Equal(new TimeOnly(13, 0), horario.Fechamento);
    }
}
