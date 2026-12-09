using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Atendimento;

public class ConversaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Iniciar_PacienteNovo_ComecaNovaSemJanelaAberta()
    {
        var paciente = Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora);

        var conversa = Conversa.Iniciar(paciente, Agora);

        Assert.Equal(paciente.Id, conversa.PacienteId);
        Assert.Equal(paciente.ClinicaId, conversa.ClinicaId);
        Assert.Equal(EstadoConversa.Nova, conversa.Estado);
        Assert.Equal(Agora, conversa.IniciadaEm);
        Assert.Null(conversa.JanelaAbertaAte);
        Assert.Null(conversa.Resumo);
        Assert.Null(conversa.TransferidaParaHumanoEm);
        Assert.False(conversa.JanelaAberta(Agora));
    }

    [Fact]
    public void RegistrarMensagemDoPaciente_PrimeiraMensagem_AbreJanelaDe24Horas()
    {
        var conversa = NovaConversa();

        conversa.RegistrarMensagemDoPaciente(Agora);

        Assert.Equal(Agora.AddHours(24), conversa.JanelaAbertaAte);
        Assert.True(conversa.JanelaAberta(Agora.AddHours(23).AddMinutes(59)));
        Assert.False(conversa.JanelaAberta(Agora.AddHours(24)));
    }

    [Fact]
    public void RegistrarMensagemDoPaciente_NovaMensagem_RenovaAJanela()
    {
        var conversa = NovaConversa();
        conversa.RegistrarMensagemDoPaciente(Agora);

        conversa.RegistrarMensagemDoPaciente(Agora.AddHours(10));

        Assert.Equal(Agora.AddHours(34), conversa.JanelaAbertaAte);
    }

    [Fact]
    public void RegistrarMensagemDoPaciente_MensagemAntigaProcessadaDepois_NaoEncurtaAJanela()
    {
        var conversa = NovaConversa();
        conversa.RegistrarMensagemDoPaciente(Agora.AddHours(10));

        conversa.RegistrarMensagemDoPaciente(Agora);

        Assert.Equal(Agora.AddHours(34), conversa.JanelaAbertaAte);
    }

    [Fact]
    public void AtualizarResumo_TextoValido_SubstituiOResumoAnterior()
    {
        var conversa = NovaConversa();
        conversa.AtualizarResumo("Perguntou sobre limpeza de pele.");

        conversa.AtualizarResumo("  Perguntou sobre limpeza de pele e quer horário à tarde. ");

        Assert.Equal("Perguntou sobre limpeza de pele e quer horário à tarde.", conversa.Resumo);
    }

    [Fact]
    public void AtualizarResumo_AcimaDoLimite_LancaArgumentOutOfRangeException()
    {
        var resumo = new string('a', Conversa.TamanhoMaximoResumo + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => NovaConversa().AtualizarResumo(resumo));
    }

    private static Conversa NovaConversa() =>
        Conversa.Iniciar(Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora), Agora);
}
