using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Atendimento;

public class PrazosDaConversaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly TimeSpan TempoLimite = TimeSpan.FromHours(2);

    [Fact]
    public void AplicarPrazos_MenosDe24HorasSemMensagem_NaoMuda()
    {
        var conversa = ConversaAtendendo();

        var vencido = conversa.AplicarPrazos(Agora.AddHours(23).AddMinutes(59), TempoLimite);

        Assert.Equal(PrazoVencido.Nenhum, vencido);
        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
    }

    [Fact]
    public void AplicarPrazos_24HorasDepoisDaUltimaMensagem_Encerra()
    {
        var conversa = ConversaAtendendo();
        conversa.RegistrarMensagemDoPaciente(Agora.AddHours(5));

        Assert.Equal(PrazoVencido.Nenhum, conversa.AplicarPrazos(Agora.AddHours(24), TempoLimite));
        var vencido = conversa.AplicarPrazos(Agora.AddHours(29), TempoLimite);

        Assert.Equal(PrazoVencido.Inatividade, vencido);
        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
        Assert.Equal(MotivoTransicao.Inatividade, conversa.Transicoes[^1].Motivo);
    }

    [Fact]
    public void AplicarPrazos_NovaSemMensagem_EncerraUmDiaDepoisDoInicio()
    {
        var conversa = Conversa.Iniciar(NovoPaciente(), Agora);

        Assert.Equal(Agora.AddDays(1), conversa.InativaApos);
        Assert.Equal(PrazoVencido.Inatividade, conversa.AplicarPrazos(Agora.AddDays(1), TempoLimite));
        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
    }

    [Fact]
    public void AplicarPrazos_JaEncerrada_NaoMuda()
    {
        var conversa = ConversaAtendendo();
        conversa.EncerrarPorInatividade(Agora.AddDays(1));

        Assert.Equal(PrazoVencido.Nenhum, conversa.AplicarPrazos(Agora.AddDays(3), TempoLimite));
    }

    [Fact]
    public void AplicarPrazos_ComAEquipeDentroDoTempoLimite_NaoMuda()
    {
        var conversa = ConversaAtendendo();
        conversa.TransferirParaHumano("Reclamação.", Agora.AddMinutes(10), "Paciente quer reclamar.");

        var vencido = conversa.AplicarPrazos(Agora.AddMinutes(10) + TempoLimite - TimeSpan.FromSeconds(1), TempoLimite);

        Assert.Equal(PrazoVencido.Nenhum, vencido);
        Assert.Equal(EstadoConversa.AguardandoHumano, conversa.Estado);
    }

    [Fact]
    public void AplicarPrazos_PassouOTempoLimiteComAEquipe_VoltaParaOAgenteEFechaOHandoff()
    {
        var conversa = ConversaAtendendo();
        var handoff = conversa.TransferirParaHumano("Reclamação.", Agora.AddMinutes(10), "Paciente quer reclamar.");
        var limite = Agora.AddMinutes(10) + TempoLimite;

        var vencido = conversa.AplicarPrazos(limite, TempoLimite);

        Assert.Equal(PrazoVencido.TempoLimiteDoHandoff, vencido);
        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
        Assert.Equal(MotivoTransicao.TempoLimiteDoHandoff, conversa.Transicoes[^1].Motivo);
        Assert.False(handoff.Aberto);
        Assert.Equal(limite, handoff.ResolvidoEm);
        Assert.Equal(MotivoTransicao.TempoLimiteDoHandoff, handoff.ResolvidoPor);
    }

    [Fact]
    public void AplicarPrazos_ComAEquipeE24HorasSemMensagem_EncerraEFechaOHandoffPorInatividade()
    {
        var conversa = ConversaAtendendo();
        var handoff = conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");

        var vencido = conversa.AplicarPrazos(Agora.AddDays(1), TempoLimite);

        Assert.Equal(PrazoVencido.Inatividade, vencido);
        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
        Assert.Equal(MotivoTransicao.Inatividade, handoff.ResolvidoPor);
    }

    [Fact]
    public void AplicarPrazos_TempoLimiteZero_LancaArgumentOutOfRange()
    {
        var conversa = ConversaAtendendo();

        Assert.Throws<ArgumentOutOfRangeException>(() => conversa.AplicarPrazos(Agora, TimeSpan.Zero));
    }

    [Fact]
    public void DevolverAoAgentePelaRecepcao_FechaOHandoffComOMotivo()
    {
        var conversa = ConversaAtendendo();
        var handoff = conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");

        conversa.DevolverAoAgentePelaRecepcao(Agora.AddMinutes(30));

        Assert.Equal(MotivoTransicao.RecepcaoEncerrou, handoff.ResolvidoPor);
        Assert.Equal(Agora.AddMinutes(30), handoff.ResolvidoEm);
    }

    [Fact]
    public void Resolver_AvisoARecepcaoPendente_CancelaOAviso()
    {
        var conversa = ConversaAtendendo();
        var handoff = conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");

        conversa.DevolverAoAgentePorTempoLimite(Agora.AddHours(2));

        Assert.Equal(SituacaoAvisoRecepcao.Cancelado, handoff.AvisoARecepcao);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);
    }

    [Fact]
    public void Resolver_AvisoARecepcaoJaEnviado_MantemEnviado()
    {
        var conversa = ConversaAtendendo();
        var handoff = conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");
        handoff.RegistrarRecepcaoAvisada("wamid.aviso-0001", Agora.AddSeconds(5));

        conversa.DevolverAoAgentePorTempoLimite(Agora.AddHours(2));

        Assert.Equal(SituacaoAvisoRecepcao.Enviado, handoff.AvisoARecepcao);
        Assert.False(handoff.DeveAvisarEspera);
    }

    [Fact]
    public void PacienteVoltaDepoisDeEncerrar_NovaTransferenciaAbreOutroHandoff()
    {
        var conversa = ConversaAtendendo();
        var primeiro = conversa.TransferirParaHumano("Reclamação.", Agora, "Paciente quer reclamar.");
        conversa.AplicarPrazos(Agora.AddDays(1), TempoLimite);

        conversa.RegistrarMensagemDoPaciente(Agora.AddDays(2));
        var segundo = conversa.TransferirParaHumano("Pediu uma pessoa.", Agora.AddDays(2), "Quer falar com a equipe.");

        Assert.False(primeiro.Aberto);
        Assert.True(segundo.Aberto);
        Assert.Single(conversa.Handoffs, h => h.Aberto);
    }

    private static Paciente NovoPaciente() => Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);

    private static Conversa ConversaAtendendo()
    {
        var conversa = Conversa.Iniciar(NovoPaciente(), Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        return conversa;
    }
}
