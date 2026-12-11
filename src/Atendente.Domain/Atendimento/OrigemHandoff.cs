namespace Atendente.Domain.Atendimento;

/// <summary>Por que a conversa foi para a equipe.</summary>
public enum OrigemHandoff
{
    /// <summary>O agente decidiu transferir, com o motivo dele.</summary>
    Agente,

    /// <summary>O agente não conseguiu responder (falha técnica) e a equipe assume.</summary>
    FalhaNoAtendimento,

    /// <summary>A clínica passou do limite de gasto diário com a IA: a equipe atende até o dia seguinte.</summary>
    LimiteDeGasto,
}
