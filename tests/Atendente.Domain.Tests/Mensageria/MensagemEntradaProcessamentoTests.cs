using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class MensagemEntradaProcessamentoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    private static readonly Guid ClinicaId = Guid.CreateVersion7(Agora);
    private static readonly TimeSpan TempoLimite = TimeSpan.FromMinutes(5);
    private static readonly PoliticaDeTentativas Politica = new(3, TimeSpan.FromSeconds(10));

    [Fact]
    public void IniciarProcessamento_MensagemPendente_FicaProcessandoEContaATentativa()
    {
        var mensagem = NovaMensagem();

        mensagem.IniciarProcessamento(Agora, TempoLimite);

        Assert.Equal(StatusMensagemEntrada.Processando, mensagem.Status);
        Assert.Equal(1, mensagem.Tentativas);
    }

    [Fact]
    public void IniciarProcessamento_MensagemPendente_ReservaAteOTempoLimite()
    {
        var mensagem = NovaMensagem();

        mensagem.IniciarProcessamento(Agora, TempoLimite);

        Assert.Equal(Agora + TempoLimite, mensagem.ProximoProcessamentoEm);
    }

    [Fact]
    public void IniciarProcessamento_ReservaDeOutroWorkerVencida_RetomaContandoMaisUmaTentativa()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);

        mensagem.IniciarProcessamento(Agora + TempoLimite, TempoLimite);

        Assert.Equal(StatusMensagemEntrada.Processando, mensagem.Status);
        Assert.Equal(2, mensagem.Tentativas);
    }

    [Fact]
    public void IniciarProcessamento_MensagemJaProcessada_LancaInvalidOperationException()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);
        mensagem.ConcluirProcessamento(Agora);

        Assert.Throws<InvalidOperationException>(() => mensagem.IniciarProcessamento(Agora, TempoLimite));
    }

    [Fact]
    public void ConcluirProcessamento_MensagemProcessando_FicaProcessada()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);

        mensagem.ConcluirProcessamento(Agora.AddSeconds(3));

        Assert.Equal(StatusMensagemEntrada.Processada, mensagem.Status);
        Assert.Equal(Agora.AddSeconds(3), mensagem.AtualizadaEm);
    }

    [Fact]
    public void ConcluirProcessamento_MensagemNaoReservada_LancaInvalidOperationException()
    {
        var mensagem = NovaMensagem();

        Assert.Throws<InvalidOperationException>(() => mensagem.ConcluirProcessamento(Agora));
    }

    [Fact]
    public void RegistrarFalha_AindaComTentativas_VoltaParaPendenteDepoisDaEspera()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);

        mensagem.RegistrarFalha(Agora, "TimeoutException: a IA não respondeu", Politica);

        Assert.Equal(StatusMensagemEntrada.Pendente, mensagem.Status);
        Assert.Equal(Agora.AddSeconds(10), mensagem.ProximoProcessamentoEm);
        Assert.Equal("TimeoutException: a IA não respondeu", mensagem.UltimoErro);
    }

    [Fact]
    public void RegistrarFalha_SegundaFalha_EsperaODobro()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);
        mensagem.RegistrarFalha(Agora, "erro", Politica);
        var horaDaSegunda = Agora.AddSeconds(10);
        mensagem.IniciarProcessamento(horaDaSegunda, TempoLimite);

        mensagem.RegistrarFalha(horaDaSegunda, "erro", Politica);

        Assert.Equal(horaDaSegunda.AddSeconds(20), mensagem.ProximoProcessamentoEm);
    }

    [Fact]
    public void RegistrarFalha_UltimaTentativa_MarcaFalhou()
    {
        var mensagem = NovaMensagem();
        for (var tentativa = 1; tentativa <= Politica.MaximoDeTentativas; tentativa++)
        {
            mensagem.IniciarProcessamento(Agora, TempoLimite);
            mensagem.RegistrarFalha(Agora, "erro", Politica);
        }

        Assert.Equal(StatusMensagemEntrada.Falhou, mensagem.Status);
        Assert.Equal(Politica.MaximoDeTentativas, mensagem.Tentativas);
    }

    [Fact]
    public void RegistrarFalha_Definitiva_MarcaFalhouNaPrimeiraTentativa()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);

        mensagem.RegistrarFalha(Agora, "FalhaNaIaException: a IA recusou", Politica, definitiva: true);

        Assert.Equal(StatusMensagemEntrada.Falhou, mensagem.Status);
        Assert.Equal(1, mensagem.Tentativas);
        Assert.Equal("FalhaNaIaException: a IA recusou", mensagem.UltimoErro);
    }

    [Fact]
    public void RegistrarFalha_ErroMuitoLongo_GuardaSoOComecoDele()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);

        mensagem.RegistrarFalha(Agora, new string('x', MensagemEntrada.TamanhoMaximoErro + 500), Politica);

        Assert.Equal(MensagemEntrada.TamanhoMaximoErro, mensagem.UltimoErro!.Length);
    }

    [Fact]
    public void ConcluirProcessamento_DepoisDeUmaFalha_LimpaOUltimoErro()
    {
        var mensagem = NovaMensagem();
        mensagem.IniciarProcessamento(Agora, TempoLimite);
        mensagem.RegistrarFalha(Agora, "erro", Politica);
        mensagem.IniciarProcessamento(Agora.AddSeconds(10), TempoLimite);

        mensagem.ConcluirProcessamento(Agora.AddSeconds(11));

        Assert.Null(mensagem.UltimoErro);
    }

    private static MensagemEntrada NovaMensagem() =>
        MensagemEntrada.Criar(ClinicaId, "wamid.ficticio-0001", "5563999990001", """{"messages":[]}""", Agora);
}
