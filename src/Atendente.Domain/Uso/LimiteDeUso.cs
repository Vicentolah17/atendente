namespace Atendente.Domain.Uso;

/// <summary>Qual limite de uso impede a IA de responder agora.</summary>
public enum LimiteDeUso
{
    /// <summary>Nenhum: a IA pode responder.</summary>
    Nenhum,

    /// <summary>O paciente mandou mais mensagens hoje do que a clínica permite.</summary>
    MensagensDoPaciente,

    /// <summary>A clínica já gastou hoje o máximo permitido com a IA.</summary>
    GastoDaClinica,
}
