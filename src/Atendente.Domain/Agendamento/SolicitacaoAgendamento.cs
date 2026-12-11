using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Agendamento;

/// <summary>
/// O pedido de agendamento que o agente registra para a recepção confirmar. Guarda a preferência
/// do paciente (procedimento, dia e período), não um horário marcado.
/// </summary>
public sealed class SolicitacaoAgendamento : IPertenceAClinica
{
    public const int TamanhoMaximoProcedimento = 150;

    public const int TamanhoMaximoObservacao = 500;

    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public Guid PacienteId { get; private set; }

    /// <summary>A conversa em que o pedido foi feito, para a recepção ler o contexto.</summary>
    public Guid ConversaId { get; private set; }

    /// <summary>O procedimento, com o nome do cadastro da clínica sempre que possível.</summary>
    public string Procedimento { get; private set; } = string.Empty;

    /// <summary>O dia que o paciente prefere, no calendário da clínica. Vazio: qualquer dia.</summary>
    public DateOnly? DataPreferida { get; private set; }

    /// <summary>O período que o paciente prefere. Vazio: qualquer período.</summary>
    public PeriodoDoDia? Periodo { get; private set; }

    /// <summary>O que mais a recepção precisa saber, como "só pode depois das 17h".</summary>
    public string? Observacao { get; private set; }

    public StatusSolicitacao Status { get; private set; }

    public DateTimeOffset CriadaEm { get; private set; }

    public DateTimeOffset AtualizadaEm { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private SolicitacaoAgendamento()
    {
    }

    /// <summary>Registra o pedido como Pendente, na clínica do paciente.</summary>
    public static SolicitacaoAgendamento Criar(
        Paciente paciente,
        Conversa conversa,
        string procedimento,
        DateOnly? dataPreferida,
        PeriodoDoDia? periodo,
        string? observacao,
        DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(paciente);
        ArgumentNullException.ThrowIfNull(conversa);

        if (conversa.PacienteId != paciente.Id)
        {
            throw new ArgumentException("A conversa é de outro paciente.", nameof(conversa));
        }

        var agoraUtc = agora.ToUniversalTime();
        var solicitacao = new SolicitacaoAgendamento
        {
            Id = Guid.CreateVersion7(agoraUtc),
            ClinicaId = paciente.ClinicaId,
            PacienteId = paciente.Id,
            ConversaId = conversa.Id,
            Procedimento = LimparProcedimento(procedimento),
            Status = StatusSolicitacao.Pendente,
            CriadaEm = agoraUtc,
        };
        solicitacao.AlterarPreferencia(dataPreferida, periodo, observacao, agora);

        return solicitacao;
    }

    /// <summary>Se o pedido é deste procedimento, sem diferença de maiúsculas ou espaços nas pontas.</summary>
    public bool EhDoProcedimento(string procedimento) =>
        string.Equals(Procedimento, procedimento?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Se a preferência já é exatamente esta.</summary>
    public bool TemAPreferencia(DateOnly? dataPreferida, PeriodoDoDia? periodo, string? observacao) =>
        DataPreferida == dataPreferida && Periodo == periodo && Observacao == LimparObservacao(observacao);

    /// <summary>
    /// O paciente mudou o dia, o período ou a observação antes de a recepção confirmar.
    /// Depois de confirmado ou cancelado, a mudança vira um pedido novo.
    /// </summary>
    public void AlterarPreferencia(DateOnly? dataPreferida, PeriodoDoDia? periodo, string? observacao, DateTimeOffset agora)
    {
        if (Status != StatusSolicitacao.Pendente)
        {
            throw new InvalidOperationException($"Só um pedido pendente muda de preferência; este está {Status}.");
        }

        if (periodo is { } definido && !Enum.IsDefined(definido))
        {
            throw new ArgumentOutOfRangeException(nameof(periodo), periodo, "Período do dia desconhecido.");
        }

        DataPreferida = dataPreferida;
        Periodo = periodo;
        Observacao = LimparObservacao(observacao);
        AtualizadaEm = agora.ToUniversalTime();
    }

    /// <summary>A recepção combinou o horário com o paciente. Só um pedido pendente pode ser confirmado.</summary>
    public void Confirmar(DateTimeOffset agora) => Concluir(StatusSolicitacao.Confirmada, agora);

    /// <summary>O pedido não vai acontecer: o paciente desistiu ou a recepção não conseguiu marcar.</summary>
    public void Cancelar(DateTimeOffset agora) => Concluir(StatusSolicitacao.Cancelada, agora);

    /// <summary>
    /// Confirmado ou cancelado, o pedido não volta atrás: se o paciente mudar de ideia, o agente
    /// registra um pedido novo.
    /// </summary>
    private void Concluir(StatusSolicitacao status, DateTimeOffset agora)
    {
        if (Status != StatusSolicitacao.Pendente)
        {
            throw new InvalidOperationException($"Só um pedido pendente pode ficar {status}; este está {Status}.");
        }

        Status = status;
        AtualizadaEm = agora.ToUniversalTime();
    }

    private static string LimparProcedimento(string procedimento)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(procedimento);
        var limpo = procedimento.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpo.Length, TamanhoMaximoProcedimento, nameof(procedimento));

        return limpo;
    }

    private static string? LimparObservacao(string? observacao)
    {
        if (string.IsNullOrWhiteSpace(observacao))
        {
            return null;
        }

        var limpa = observacao.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limpa.Length, TamanhoMaximoObservacao, nameof(observacao));

        return limpa;
    }
}
