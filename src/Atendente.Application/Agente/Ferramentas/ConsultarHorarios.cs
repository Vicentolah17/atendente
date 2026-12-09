using System.Text.Json;
using Atendente.Application.Ia;
using Atendente.Application.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>Os horários de funcionamento da clínica na semana e se ela está aberta agora.</summary>
public sealed class ConsultarHorarios(IAppDbContext banco) : IFerramentaDoAgente
{
    public const string Nome = "consultar_horarios";

    public FerramentaLlm Definicao { get; } = new(
        Nome,
        "Devolve os horários de funcionamento da clínica em cada dia da semana e se ela está aberta agora. " +
        "Use quando o paciente perguntar quando a clínica atende, se está aberta ou antes de falar de dia e horário. " +
        "Não traz horários livres na agenda: quem confirma o horário é a equipe.",
        JsonDasFerramentas.Esquema(new
        {
            type = "object",
            properties = new { },
            required = Array.Empty<string>(),
        }));

    public async Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        // O filtro de clínica do DbContext garante que só vêm horários da clínica atual.
        var horarios = await banco.HorariosFuncionamento
            .AsNoTracking()
            .OrderBy(h => h.Abertura)
            .ToListAsync(cancellationToken);

        var agora = contexto.Clinica.HorarioLocal(contexto.Agora);
        var horaAgora = TimeOnly.FromDateTime(agora.DateTime);

        if (horarios.Count == 0)
        {
            return JsonDasFerramentas.Escrever(new
            {
                Agora = Calendario.DataEHora(agora),
                Observacao = "A clínica não tem horários cadastrados. Não invente: diga que vai confirmar com a equipe.",
            });
        }

        return JsonDasFerramentas.Escrever(new
        {
            Agora = Calendario.DataEHora(agora),
            AbertaAgora = horarios.Any(h => h.Contem(agora.DayOfWeek, horaAgora)),
            Dias = Calendario.SemanaDaClinica.Select(dia =>
            {
                var faixas = horarios.Where(h => h.DiaDaSemana == dia).ToList();
                return new
                {
                    Dia = Calendario.NomeDoDia(dia),
                    Horario = faixas.Count == 0
                        ? "fechada"
                        : string.Join(" e ", faixas.Select(f => $"{Calendario.Hora(f.Abertura)} às {Calendario.Hora(f.Fechamento)}")),
                };
            }),
        });
    }
}
