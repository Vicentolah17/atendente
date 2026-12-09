namespace Atendente.Domain.Atendimento;

/// <summary>O que fez a conversa mudar de estado. Fica gravado em cada transição.</summary>
public enum MotivoTransicao
{
    /// <summary>O paciente mandou a primeira mensagem.</summary>
    PrimeiraMensagem,

    /// <summary>O paciente voltou a escrever numa conversa encerrada.</summary>
    PacienteVoltou,

    /// <summary>O agente registrou um pedido de agendamento.</summary>
    PedidoDeAgendamento,

    /// <summary>Um gatilho de handoff passou a conversa para a equipe.</summary>
    TransferenciaParaHumano,

    /// <summary>A recepção encerrou o atendimento e devolveu a conversa ao agente.</summary>
    RecepcaoEncerrou,

    /// <summary>A equipe não assumiu dentro do tempo limite configurado e o agente voltou.</summary>
    TempoLimiteDoHandoff,

    /// <summary>Ninguém escreveu por 24 horas.</summary>
    Inatividade,
}
