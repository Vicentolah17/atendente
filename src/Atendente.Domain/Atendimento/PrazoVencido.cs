namespace Atendente.Domain.Atendimento;

/// <summary>O que a rotina de prazos fez com a conversa.</summary>
public enum PrazoVencido
{
    /// <summary>Nenhum prazo venceu: a conversa continua como estava.</summary>
    Nenhum,

    /// <summary>24 horas sem mensagem: a conversa foi encerrada.</summary>
    Inatividade,

    /// <summary>A equipe não assumiu a tempo: a conversa voltou para o agente.</summary>
    TempoLimiteDoHandoff,
}
