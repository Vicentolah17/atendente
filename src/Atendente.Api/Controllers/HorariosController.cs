using Atendente.Api.Autenticacao;
using Atendente.Api.Filters;
using Atendente.Application.Tenancy;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// Os horários de atendimento de uma clínica, no fuso dela. O Admin e a própria clínica trocam a
/// semana inteira de uma vez: é assim que a clínica pensa no horário dela.
/// </summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[ErrosDeValidacaoDoDominio]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/horarios")]
public sealed class HorariosController(AppDbContext contexto, ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<SemanaDeAtendimento>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(CancellationToken cancellationToken)
    {
        if (!await ClinicaExisteAsync(cancellationToken))
        {
            return NotFound();
        }

        var horarios = await contexto.HorariosFuncionamento.AsNoTracking().ToListAsync(cancellationToken);
        return Ok(Semana(horarios));
    }

    /// <summary>Troca todos os horários da clínica pelos enviados.</summary>
    [HttpPut]
    [ProducesResponseType<SemanaDeAtendimento>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Substituir(SemanaDeAtendimento semana, CancellationToken cancellationToken)
    {
        if (!await ClinicaExisteAsync(cancellationToken))
        {
            return NotFound();
        }

        var novos = semana.Faixas
            .Select(f => HorarioFuncionamento.Criar(f.DiaDaSemana!.Value, f.Abertura!.Value, f.Fechamento!.Value))
            .ToList();

        if (PrimeiraSobreposicao(novos) is { } conflito)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["faixas"] = [$"Faixas sobrepostas em {conflito.DiaDaSemana}: a faixa que começa às {conflito.Abertura} cruza com a anterior."],
            }));
        }

        // Remover e incluir na mesma gravação: o banco nunca fica com a semana pela metade.
        contexto.HorariosFuncionamento.RemoveRange(await contexto.HorariosFuncionamento.ToListAsync(cancellationToken));
        contexto.HorariosFuncionamento.AddRange(novos);
        await contexto.SaveChangesAsync(cancellationToken);

        return Ok(Semana(novos));
    }

    // Faixas que se cruzam no mesmo dia, como 08:00–12:00 e 11:00–14:00. Encostar (12:00–14:00) pode.
    private static HorarioFuncionamento? PrimeiraSobreposicao(IEnumerable<HorarioFuncionamento> horarios) =>
        horarios
            .GroupBy(h => h.DiaDaSemana)
            .SelectMany(dia => dia.OrderBy(h => h.Abertura).Zip(dia.OrderBy(h => h.Abertura).Skip(1)))
            .Where(par => par.Second.Abertura < par.First.Fechamento)
            .Select(par => par.Second)
            .FirstOrDefault();

    // Segunda primeiro, domingo por último, e as faixas do dia pela abertura.
    private static SemanaDeAtendimento Semana(IEnumerable<HorarioFuncionamento> horarios) =>
        new([.. horarios
            .OrderBy(h => ((int)h.DiaDaSemana + 6) % 7)
            .ThenBy(h => h.Abertura)
            .Select(FaixaDeHorario.De)]);

    private Task<bool> ClinicaExisteAsync(CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        return contexto.Clinicas.AnyAsync(c => c.Id == clinicaId, cancellationToken);
    }
}
