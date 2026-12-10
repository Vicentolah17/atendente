namespace Atendente.Domain.Clinicas;

/// <summary>Como o agente cuida do agendamento na clínica. Cada tipo tem a sua implementação.</summary>
public enum TipoAgenda
{
    /// <summary>
    /// Padrão: o agente registra o pedido com a preferência do paciente e a recepção confirma o horário.
    /// </summary>
    Solicitacao,
}
