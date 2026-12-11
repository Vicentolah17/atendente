using Atendente.Domain.Uso;

namespace Atendente.Domain.Tests.Uso;

public class FechamentoMensalTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 1, 3, 5, 0, TimeSpan.Zero);

    private static readonly MovimentoDoMes Movimento = new(
        new LeadsDoMes(10, 4),
        new AgendamentosDoMes(3, 1, 2, 0),
        new HandoffsDoMes(3, 1, 1, 1, 1),
        new TempoDeRespostaDoMes(25, 7.4));

    [Fact]
    public void Criar_GuardaOsNumerosEDevolveIguais()
    {
        var fechamento = FechamentoMensal.Criar(new DateOnly(2026, 11, 1), Movimento, Agora);

        Assert.Equal(new DateOnly(2026, 11, 1), fechamento.Mes);
        Assert.Equal(Movimento, fechamento.Movimento);
        Assert.Equal(Agora, fechamento.FechadoEm);
    }

    [Fact]
    public void Criar_SemResposta_MediaFicaVazia()
    {
        var semResposta = Movimento with { TempoDeResposta = new TempoDeRespostaDoMes(0, null) };

        var fechamento = FechamentoMensal.Criar(new DateOnly(2026, 11, 1), semResposta, Agora);

        Assert.Null(fechamento.MediaDeRespostaEmSegundos);
        Assert.Equal(semResposta, fechamento.Movimento);
    }

    [Fact]
    public void Criar_DiaQueNaoEhOPrimeiro_Lanca()
    {
        Assert.Throws<ArgumentException>(() => FechamentoMensal.Criar(new DateOnly(2026, 11, 15), Movimento, Agora));
    }
}
