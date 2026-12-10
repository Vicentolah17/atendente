using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agenda;

/// <summary>O que o paciente pediu, já validado, e o atendimento em que pediu.</summary>
/// <param name="DataPreferida">No calendário da clínica. Vazio: qualquer dia.</param>
/// <param name="Periodo">Vazio: qualquer período.</param>
public sealed record PedidoDeAgendamento(
    Clinica Clinica,
    Paciente Paciente,
    Conversa Conversa,
    string Procedimento,
    DateOnly? DataPreferida,
    PeriodoDoDia? Periodo,
    string? Observacao,
    DateTimeOffset Agora);
