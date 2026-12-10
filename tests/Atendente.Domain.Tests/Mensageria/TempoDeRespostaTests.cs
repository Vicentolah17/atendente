using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class TempoDeRespostaTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Fim = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid ConversaA = Guid.CreateVersion7();
    private static readonly Guid ConversaB = Guid.CreateVersion7();

    [Fact]
    public void Calcular_SemMensagens_NenhumaRespostaESemMedia()
    {
        var tempo = TempoDeResposta.Calcular([], Inicio, Fim);

        Assert.Equal(0, tempo.Respostas);
        Assert.Null(tempo.Media);
    }

    [Fact]
    public void Calcular_DuasConversas_MediaDasEsperas()
    {
        var tempo = TempoDeResposta.Calcular(
            [
                Recebida(ConversaA, 0), Enviada(ConversaA, 10),
                Recebida(ConversaB, 5), Enviada(ConversaB, 35),
            ],
            Inicio,
            Fim);

        Assert.Equal(2, tempo.Respostas);
        Assert.Equal(TimeSpan.FromSeconds(20), tempo.Media);
    }

    [Fact]
    public void Calcular_VariasMensagensSeguidas_ContaDaUltimaDoPaciente()
    {
        var tempo = TempoDeResposta.Calcular(
            [Recebida(ConversaA, 0), Recebida(ConversaA, 40), Recebida(ConversaA, 50), Enviada(ConversaA, 58)],
            Inicio,
            Fim);

        Assert.Equal(1, tempo.Respostas);
        Assert.Equal(TimeSpan.FromSeconds(8), tempo.Media);
    }

    [Fact]
    public void Calcular_DuasEnviadasSeguidas_SoAPrimeiraEhResposta()
    {
        var tempo = TempoDeResposta.Calcular(
            [Recebida(ConversaA, 0), Enviada(ConversaA, 6), Enviada(ConversaA, 7)],
            Inicio,
            Fim);

        Assert.Equal(1, tempo.Respostas);
        Assert.Equal(TimeSpan.FromSeconds(6), tempo.Media);
    }

    [Fact]
    public void Calcular_MensagemSemResposta_NaoEntra()
    {
        var tempo = TempoDeResposta.Calcular([Enviada(ConversaA, 0), Recebida(ConversaA, 10)], Inicio, Fim);

        Assert.Equal(0, tempo.Respostas);
    }

    [Fact]
    public void Calcular_ForaDeOrdem_OrdenaPorConversaEHorario()
    {
        var tempo = TempoDeResposta.Calcular(
            [Enviada(ConversaB, 12), Enviada(ConversaA, 4), Recebida(ConversaB, 10), Recebida(ConversaA, 0)],
            Inicio,
            Fim);

        Assert.Equal(2, tempo.Respostas);
        Assert.Equal(TimeSpan.FromSeconds(3), tempo.Media);
    }

    [Fact]
    public void Calcular_RespostaForaDoPeriodo_NaoEntraMesmoComAMensagemDentro()
    {
        var antes = Inicio.AddSeconds(-30);
        var tempo = TempoDeResposta.Calcular(
            [
                new MensagemNoTempo(ConversaA, DirecaoMensagem.Entrada, antes),
                new MensagemNoTempo(ConversaA, DirecaoMensagem.Saida, Inicio.AddSeconds(5)),
                new MensagemNoTempo(ConversaB, DirecaoMensagem.Entrada, Fim.AddSeconds(-5)),
                new MensagemNoTempo(ConversaB, DirecaoMensagem.Saida, Fim.AddSeconds(5)),
            ],
            Inicio,
            Fim);

        // A primeira conta: a resposta foi enviada no período. A segunda, enviada depois do fim, não.
        Assert.Equal(1, tempo.Respostas);
        Assert.Equal(TimeSpan.FromSeconds(35), tempo.Media);
    }


    private static MensagemNoTempo Recebida(Guid conversa, int segundos) =>
        new(conversa, DirecaoMensagem.Entrada, Inicio.AddMinutes(1).AddSeconds(segundos));

    private static MensagemNoTempo Enviada(Guid conversa, int segundos) =>
        new(conversa, DirecaoMensagem.Saida, Inicio.AddMinutes(1).AddSeconds(segundos));
}
