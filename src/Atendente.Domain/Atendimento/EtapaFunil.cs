namespace Atendente.Domain.Atendimento;

/// <summary>Até onde o paciente avançou no atendimento, na ordem em que acontece.</summary>
public enum EtapaFunil
{
    /// <summary>Fez o primeiro contato.</summary>
    Novo,

    /// <summary>O agente já sabe quem é e o que procura.</summary>
    Qualificado,

    /// <summary>Pediu um agendamento, que a recepção ainda vai confirmar.</summary>
    AgendamentoSolicitado,
}
