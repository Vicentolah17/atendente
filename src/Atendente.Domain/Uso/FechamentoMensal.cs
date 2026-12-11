using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Uso;

/// <summary>
/// Os números de um mês já fechado que dependem de dados de pacientes: leads, agendamentos,
/// handoffs e tempo de resposta. Gravados antes de a retenção ou um pedido de exclusão apagarem
/// esses pacientes, para o relatório do mês não mudar depois. Só números, sem dado pessoal.
/// </summary>
/// <remarks>
/// Conversas, mensagens e custo da IA não entram: já ficam no <see cref="UsoMensal"/>, que não é apagado.
/// Os status (pendente, confirmado...) ficam como estavam quando o mês foi fechado.
/// </remarks>
public sealed class FechamentoMensal : IPertenceAClinica
{
    public Guid Id { get; private set; }

    public Guid ClinicaId { get; private set; }

    /// <summary>Primeiro dia do mês, no fuso da clínica.</summary>
    public DateOnly Mes { get; private set; }

    public int LeadsNovos { get; private set; }

    public int LeadsQualificados { get; private set; }

    public int AgendamentosSolicitados { get; private set; }

    public int AgendamentosPendentes { get; private set; }

    public int AgendamentosConfirmados { get; private set; }

    public int AgendamentosCancelados { get; private set; }

    public int Handoffs { get; private set; }

    public int HandoffsPeloAgente { get; private set; }

    public int HandoffsPorFalhaNoAtendimento { get; private set; }

    public int HandoffsPorLimiteDeGasto { get; private set; }

    public int HandoffsDevolvidosPorTempoLimite { get; private set; }

    public int Respostas { get; private set; }

    /// <summary>Vazio quando não houve resposta no mês.</summary>
    public double? MediaDeRespostaEmSegundos { get; private set; }

    public DateTimeOffset FechadoEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private FechamentoMensal()
    {
    }

    /// <summary>Os números guardados, no mesmo formato em que foram calculados.</summary>
    public MovimentoDoMes Movimento => new(
        new LeadsDoMes(LeadsNovos, LeadsQualificados),
        new AgendamentosDoMes(AgendamentosSolicitados, AgendamentosPendentes, AgendamentosConfirmados, AgendamentosCancelados),
        new HandoffsDoMes(Handoffs, HandoffsPeloAgente, HandoffsPorFalhaNoAtendimento, HandoffsPorLimiteDeGasto, HandoffsDevolvidosPorTempoLimite),
        new TempoDeRespostaDoMes(Respostas, MediaDeRespostaEmSegundos));

    /// <param name="mes">Primeiro dia do mês, no fuso da clínica.</param>
    public static FechamentoMensal Criar(DateOnly mes, MovimentoDoMes movimento, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(movimento);
        if (mes.Day != 1)
        {
            throw new ArgumentException("O mês é guardado pelo primeiro dia.", nameof(mes));
        }

        var agoraUtc = agora.ToUniversalTime();
        return new FechamentoMensal
        {
            Id = Guid.CreateVersion7(agoraUtc),
            Mes = mes,
            LeadsNovos = movimento.Leads.Novos,
            LeadsQualificados = movimento.Leads.Qualificados,
            AgendamentosSolicitados = movimento.Agendamentos.Solicitados,
            AgendamentosPendentes = movimento.Agendamentos.Pendentes,
            AgendamentosConfirmados = movimento.Agendamentos.Confirmados,
            AgendamentosCancelados = movimento.Agendamentos.Cancelados,
            Handoffs = movimento.Handoffs.Total,
            HandoffsPeloAgente = movimento.Handoffs.PeloAgente,
            HandoffsPorFalhaNoAtendimento = movimento.Handoffs.PorFalhaNoAtendimento,
            HandoffsPorLimiteDeGasto = movimento.Handoffs.PorLimiteDeGasto,
            HandoffsDevolvidosPorTempoLimite = movimento.Handoffs.DevolvidosPorTempoLimite,
            Respostas = movimento.TempoDeResposta.Respostas,
            MediaDeRespostaEmSegundos = movimento.TempoDeResposta.MediaEmSegundos,
            FechadoEm = agoraUtc,
        };
    }
}
