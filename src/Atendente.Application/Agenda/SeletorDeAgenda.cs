using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agenda;

/// <summary>Entrega a agenda que a clínica escolheu, entre as implementações registradas.</summary>
public sealed class SeletorDeAgenda(IEnumerable<IAgenda> agendas)
{
    private readonly IReadOnlyList<IAgenda> _agendas = [.. agendas];

    public IAgenda Para(Clinica clinica)
    {
        ArgumentNullException.ThrowIfNull(clinica);

        var tipo = clinica.Agente.AgendaEmUso;
        return _agendas.FirstOrDefault(a => a.Tipo == tipo)
            ?? throw new InvalidOperationException($"A clínica usa a agenda {tipo}, que não está registrada.");
    }
}
