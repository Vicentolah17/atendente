using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Atendimento;

public class HandoffTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    [Fact]
    public void TransferirParaHumano_AbreHandoffComMotivoResumoEOrigem()
    {
        var conversa = ConversaAtendendo();

        var handoff = conversa.TransferirParaHumano(
            " Paciente quer reclamar ", Agora.AddMinutes(2), " Insatisfeito com o atendimento de ontem. ", OrigemHandoff.Agente);

        Assert.Same(handoff, Assert.Single(conversa.Handoffs));
        Assert.Equal(conversa.Id, handoff.ConversaId);
        Assert.Equal(conversa.PacienteId, handoff.PacienteId);
        Assert.Equal(conversa.ClinicaId, handoff.ClinicaId);
        Assert.Equal(OrigemHandoff.Agente, handoff.Origem);
        Assert.Equal("Paciente quer reclamar", handoff.Motivo);
        Assert.Equal("Insatisfeito com o atendimento de ontem.", handoff.Resumo);
        Assert.Equal(Agora.AddMinutes(2), handoff.CriadoEm);
        Assert.True(handoff.Aberto);
        Assert.Null(handoff.ResolvidoEm);
        Assert.True(handoff.DeveAvisarEspera);
    }

    [Fact]
    public void TransferirParaHumano_SemResumo_AbreSemResumo()
    {
        var handoff = ConversaAtendendo().TransferirParaHumano("Falha técnica.", Agora, "  ", OrigemHandoff.FalhaNoAtendimento);

        Assert.Null(handoff.Resumo);
        Assert.Equal(OrigemHandoff.FalhaNoAtendimento, handoff.Origem);
    }

    [Fact]
    public void TransferirParaHumano_ResumoLongoDemais_LancaSemMudarAConversa()
    {
        var conversa = ConversaAtendendo();
        var resumo = new string('a', Handoff.TamanhoMaximoResumo + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => conversa.TransferirParaHumano("Reclamação.", Agora, resumo));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Empty(conversa.Handoffs);
        Assert.Null(conversa.TransferidaParaHumanoEm);
    }

    [Fact]
    public void TransferirParaHumano_OrigemDesconhecida_LancaSemMudarAConversa()
    {
        var conversa = ConversaAtendendo();

        Assert.Throws<ArgumentOutOfRangeException>(() => conversa.TransferirParaHumano("Reclamação.", Agora, origem: (OrigemHandoff)9));

        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Empty(conversa.Handoffs);
    }

    [Fact]
    public void TransferirParaHumano_JaComAEquipe_LancaSemAbrirOutroHandoff()
    {
        var conversa = ConversaAtendendo();
        conversa.TransferirParaHumano("Reclamação.", Agora);

        Assert.Throws<TransicaoInvalidaException>(() => conversa.TransferirParaHumano("De novo.", Agora.AddMinutes(1)));

        Assert.Single(conversa.Handoffs);
    }

    [Theory]
    [InlineData(EstadoConversa.EmAtendimento, true)]
    [InlineData(EstadoConversa.AgendamentoSolicitado, true)]
    [InlineData(EstadoConversa.AguardandoHumano, false)]
    [InlineData(EstadoConversa.Nova, false)]
    public void PodeTransferirParaHumano_SegueAMaquinaDeEstados(EstadoConversa estado, bool esperado)
    {
        var conversa = Conversa.Iniciar(Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora), Agora);
        if (estado != EstadoConversa.Nova)
        {
            conversa.RegistrarMensagemDoPaciente(Agora);
        }

        if (estado == EstadoConversa.AgendamentoSolicitado)
        {
            conversa.RegistrarPedidoDeAgendamento(Agora);
        }
        else if (estado == EstadoConversa.AguardandoHumano)
        {
            conversa.TransferirParaHumano("Reclamação.", Agora);
        }

        Assert.Equal(esperado, conversa.PodeTransferirParaHumano);
    }

    [Fact]
    public void RegistrarAvisoDeEspera_SoNaPrimeiraVez()
    {
        var handoff = ConversaAtendendo().TransferirParaHumano("Reclamação.", Agora);

        Assert.True(handoff.RegistrarAvisoDeEspera(Agora.AddMinutes(3)));
        Assert.False(handoff.RegistrarAvisoDeEspera(Agora.AddMinutes(4)));

        Assert.Equal(Agora.AddMinutes(3), handoff.AvisoDeEsperaEnviadoEm);
        Assert.False(handoff.DeveAvisarEspera);
    }

    private static Conversa ConversaAtendendo()
    {
        var conversa = Conversa.Iniciar(Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora), Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        return conversa;
    }
}
