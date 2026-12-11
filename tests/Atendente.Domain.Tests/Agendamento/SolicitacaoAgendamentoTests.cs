using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;

namespace Atendente.Domain.Tests.Agendamento;

public class SolicitacaoAgendamentoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly DateOnly Terca = new(2026, 12, 15);

    [Fact]
    public void Criar_PedidoCompleto_FicaPendenteComAPreferenciaDoPaciente()
    {
        var (paciente, conversa) = Atendimento();

        var solicitacao = SolicitacaoAgendamento.Criar(
            paciente, conversa, "  Limpeza de pele ", Terca, PeriodoDoDia.Tarde, " Só depois das 15h. ", Agora);

        Assert.Equal(StatusSolicitacao.Pendente, solicitacao.Status);
        Assert.Equal(paciente.Id, solicitacao.PacienteId);
        Assert.Equal(conversa.Id, solicitacao.ConversaId);
        Assert.Equal(paciente.ClinicaId, solicitacao.ClinicaId);
        Assert.Equal("Limpeza de pele", solicitacao.Procedimento);
        Assert.Equal(Terca, solicitacao.DataPreferida);
        Assert.Equal(PeriodoDoDia.Tarde, solicitacao.Periodo);
        Assert.Equal("Só depois das 15h.", solicitacao.Observacao);
        Assert.Equal(Agora, solicitacao.CriadaEm);
        Assert.Equal(Agora, solicitacao.AtualizadaEm);
        Assert.NotEqual(Guid.Empty, solicitacao.Id);
    }

    [Fact]
    public void Criar_SemDiaPeriodoNemObservacao_FicaEmAberto()
    {
        var (paciente, conversa) = Atendimento();

        var solicitacao = SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", null, null, "  ", Agora);

        Assert.Null(solicitacao.DataPreferida);
        Assert.Null(solicitacao.Periodo);
        Assert.Null(solicitacao.Observacao);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_SemProcedimento_LancaArgumentException(string procedimento)
    {
        var (paciente, conversa) = Atendimento();

        Assert.ThrowsAny<ArgumentException>(
            () => SolicitacaoAgendamento.Criar(paciente, conversa, procedimento, null, null, null, Agora));
    }

    [Fact]
    public void Criar_TextosLongosDemais_LancaArgumentOutOfRangeException()
    {
        var (paciente, conversa) = Atendimento();
        var procedimento = new string('a', SolicitacaoAgendamento.TamanhoMaximoProcedimento + 1);
        var observacao = new string('a', SolicitacaoAgendamento.TamanhoMaximoObservacao + 1);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => SolicitacaoAgendamento.Criar(paciente, conversa, procedimento, null, null, null, Agora));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", null, null, observacao, Agora));
    }

    [Fact]
    public void Criar_ConversaDeOutroPaciente_LancaArgumentException()
    {
        var (paciente, _) = Atendimento();
        var (_, conversaDeOutro) = Atendimento("5563900000002");

        Assert.Throws<ArgumentException>(
            () => SolicitacaoAgendamento.Criar(paciente, conversaDeOutro, "Avaliação", null, null, null, Agora));
    }

    [Fact]
    public void Criar_PeriodoDesconhecido_LancaArgumentOutOfRangeException()
    {
        var (paciente, conversa) = Atendimento();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", null, (PeriodoDoDia)9, null, Agora));
    }

    [Theory]
    [InlineData("Limpeza de pele", true)]
    [InlineData("  LIMPEZA DE PELE ", true)]
    [InlineData("Peeling químico", false)]
    public void EhDoProcedimento_ComparaSemMaiusculasNemEspacos(string procedimento, bool esperado)
    {
        var (paciente, conversa) = Atendimento();
        var solicitacao = SolicitacaoAgendamento.Criar(paciente, conversa, "Limpeza de pele", null, null, null, Agora);

        Assert.Equal(esperado, solicitacao.EhDoProcedimento(procedimento));
    }

    [Fact]
    public void TemAPreferencia_ComparaDiaPeriodoEObservacao()
    {
        var (paciente, conversa) = Atendimento();
        var solicitacao = SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", Terca, PeriodoDoDia.Manha, "Depois das 9h", Agora);

        Assert.True(solicitacao.TemAPreferencia(Terca, PeriodoDoDia.Manha, " Depois das 9h "));
        Assert.False(solicitacao.TemAPreferencia(Terca, PeriodoDoDia.Tarde, "Depois das 9h"));
        Assert.False(solicitacao.TemAPreferencia(Terca.AddDays(1), PeriodoDoDia.Manha, "Depois das 9h"));
        Assert.False(solicitacao.TemAPreferencia(Terca, PeriodoDoDia.Manha, null));
    }

    [Fact]
    public void AlterarPreferencia_Pendente_TrocaDiaPeriodoEObservacao()
    {
        var (paciente, conversa) = Atendimento();
        var solicitacao = SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", Terca, PeriodoDoDia.Manha, "Depois das 9h", Agora);
        var depois = Agora.AddMinutes(5);

        solicitacao.AlterarPreferencia(Terca.AddDays(2), PeriodoDoDia.Tarde, null, depois);

        Assert.Equal(Terca.AddDays(2), solicitacao.DataPreferida);
        Assert.Equal(PeriodoDoDia.Tarde, solicitacao.Periodo);
        Assert.Null(solicitacao.Observacao);
        Assert.Equal(Agora, solicitacao.CriadaEm);
        Assert.Equal(depois, solicitacao.AtualizadaEm);
        Assert.Equal(StatusSolicitacao.Pendente, solicitacao.Status);
    }

    [Fact]
    public void Confirmar_Pendente_FicaConfirmada()
    {
        var solicitacao = Pendente();

        solicitacao.Confirmar(Agora.AddHours(1));

        Assert.Equal(StatusSolicitacao.Confirmada, solicitacao.Status);
        Assert.Equal(Agora.AddHours(1), solicitacao.AtualizadaEm);
    }

    [Fact]
    public void Cancelar_Pendente_FicaCancelada()
    {
        var solicitacao = Pendente();

        solicitacao.Cancelar(Agora.AddHours(1));

        Assert.Equal(StatusSolicitacao.Cancelada, solicitacao.Status);
        Assert.Equal(Agora.AddHours(1), solicitacao.AtualizadaEm);
    }

    [Theory]
    [InlineData(StatusSolicitacao.Confirmada, StatusSolicitacao.Confirmada)]
    [InlineData(StatusSolicitacao.Confirmada, StatusSolicitacao.Cancelada)]
    [InlineData(StatusSolicitacao.Cancelada, StatusSolicitacao.Confirmada)]
    [InlineData(StatusSolicitacao.Cancelada, StatusSolicitacao.Cancelada)]
    public void Concluir_JaConcluida_LancaENaoMuda(StatusSolicitacao primeiro, StatusSolicitacao depois)
    {
        var solicitacao = Pendente();
        Concluir(solicitacao, primeiro, Agora.AddHours(1));

        Assert.Throws<InvalidOperationException>(() => Concluir(solicitacao, depois, Agora.AddHours(2)));

        Assert.Equal(primeiro, solicitacao.Status);
        Assert.Equal(Agora.AddHours(1), solicitacao.AtualizadaEm);
    }

    [Fact]
    public void AlterarPreferencia_Confirmada_Lanca()
    {
        var solicitacao = Pendente();
        solicitacao.Confirmar(Agora.AddHours(1));

        Assert.Throws<InvalidOperationException>(() => solicitacao.AlterarPreferencia(Terca, PeriodoDoDia.Noite, null, Agora.AddHours(2)));
    }

    private static SolicitacaoAgendamento Pendente()
    {
        var (paciente, conversa) = Atendimento();
        return SolicitacaoAgendamento.Criar(paciente, conversa, "Avaliação", Terca, PeriodoDoDia.Manha, null, Agora);
    }

    private static void Concluir(SolicitacaoAgendamento solicitacao, StatusSolicitacao status, DateTimeOffset agora)
    {
        if (status == StatusSolicitacao.Confirmada)
        {
            solicitacao.Confirmar(agora);
        }
        else
        {
            solicitacao.Cancelar(agora);
        }
    }

    private static (Paciente Paciente, Conversa Conversa) Atendimento(string telefone = "5563900000001")
    {
        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, Agora);
        return (paciente, Conversa.Iniciar(paciente, Agora));
    }
}
