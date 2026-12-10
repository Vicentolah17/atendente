namespace Atendente.Domain.Agendamento;

/// <summary>O período do dia que o paciente prefere, como ele costuma dizer.</summary>
public enum PeriodoDoDia
{
    /// <summary>Até o meio-dia.</summary>
    Manha,

    /// <summary>Do meio-dia às 18h.</summary>
    Tarde,

    /// <summary>A partir das 18h.</summary>
    Noite,
}
