namespace Atendente.Domain.Atendimento;

/// <summary>
/// Estados da conversa (seção 7 da arquitetura). As transições permitidas estão em <see cref="MaquinaDeEstadosDaConversa"/>.
/// </summary>
public enum EstadoConversa
{
    /// <summary>Criada, ainda sem resposta do agente.</summary>
    Nova,

    /// <summary>O agente está respondendo.</summary>
    EmAtendimento,

    /// <summary>O agente registrou um pedido de agendamento.</summary>
    AgendamentoSolicitado,

    /// <summary>Transferida para a equipe: o agente fica em silêncio.</summary>
    AguardandoHumano,

    /// <summary>Sem mensagem há 24 horas. Reabre se o paciente voltar a escrever.</summary>
    Encerrada,
}
