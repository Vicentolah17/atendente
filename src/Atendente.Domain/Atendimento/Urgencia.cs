namespace Atendente.Domain.Atendimento;

/// <summary>Com que pressa o paciente quer ser atendido, como o agente percebeu na conversa.</summary>
public enum Urgencia
{
    /// <summary>Só está pesquisando, sem data em mente.</summary>
    Baixa,

    /// <summary>Quer fazer nas próximas semanas.</summary>
    Media,

    /// <summary>Quer resolver nos próximos dias ou relata dor ou incômodo forte.</summary>
    Alta,
}
