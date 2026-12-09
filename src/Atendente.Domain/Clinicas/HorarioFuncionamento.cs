namespace Atendente.Domain.Clinicas;

/// <summary>
/// Uma faixa de atendimento da clínica num dia da semana, no fuso da clínica.
/// Um dia pode ter mais de uma faixa, como manhã e tarde com pausa para o almoço.
/// </summary>
public sealed class HorarioFuncionamento : IPertenceAClinica
{
    public Guid Id { get; private set; }

    /// <summary>Preenchida na gravação com a clínica do escopo (veja IPertenceAClinica).</summary>
    public Guid ClinicaId { get; private set; }

    public DayOfWeek DiaDaSemana { get; private set; }

    public TimeOnly Abertura { get; private set; }

    public TimeOnly Fechamento { get; private set; }

    // Usado pelo EF Core ao ler do banco.
    private HorarioFuncionamento()
    {
    }

    public static HorarioFuncionamento Criar(DayOfWeek diaDaSemana, TimeOnly abertura, TimeOnly fechamento)
    {
        var horario = new HorarioFuncionamento { Id = Guid.CreateVersion7() };
        horario.Alterar(diaDaSemana, abertura, fechamento);

        return horario;
    }

    /// <summary>A faixa termina no mesmo dia: atendimento que passa da meia-noite vira duas faixas.</summary>
    public void Alterar(DayOfWeek diaDaSemana, TimeOnly abertura, TimeOnly fechamento)
    {
        if (!Enum.IsDefined(diaDaSemana))
        {
            throw new ArgumentOutOfRangeException(nameof(diaDaSemana), diaDaSemana, "Dia da semana inválido.");
        }

        if (abertura >= fechamento)
        {
            throw new ArgumentException($"A abertura ({abertura}) deve ser antes do fechamento ({fechamento}).", nameof(abertura));
        }

        DiaDaSemana = diaDaSemana;
        Abertura = abertura;
        Fechamento = fechamento;
    }

    /// <summary>Se a clínica atende nesse dia e horário. O fechamento já conta como fechado.</summary>
    public bool Contem(DayOfWeek diaDaSemana, TimeOnly horario) =>
        diaDaSemana == DiaDaSemana && horario >= Abertura && horario < Fechamento;
}
