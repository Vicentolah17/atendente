namespace Atendente.Domain.Agendamento;

/// <summary>Onde está o pedido de agendamento do paciente.</summary>
public enum StatusSolicitacao
{
    /// <summary>Registrado pelo agente, esperando a recepção confirmar o horário.</summary>
    Pendente,

    /// <summary>A recepção combinou o horário com o paciente.</summary>
    Confirmada,

    /// <summary>Não vai acontecer: o paciente desistiu ou a recepção não conseguiu marcar.</summary>
    Cancelada,
}
