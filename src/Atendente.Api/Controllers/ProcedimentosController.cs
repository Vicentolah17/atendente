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
/// Os procedimentos de uma clínica, de onde o agente tira nomes, preços e durações. O Admin e a
/// própria clínica cadastram; procedimento não é excluído, é desativado.
/// </summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[ErrosDeValidacaoDoDominio]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/procedimentos")]
public sealed class ProcedimentosController(AppDbContext contexto, ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProcedimentoDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Listar(CancellationToken cancellationToken)
    {
        if (!await ClinicaExisteAsync(cancellationToken))
        {
            return NotFound();
        }

        // O filtro de clínica do EF Core já restringe à clínica da rota.
        var procedimentos = await contexto.Procedimentos.AsNoTracking().OrderBy(p => p.Nome).ToListAsync(cancellationToken);
        return Ok(procedimentos.Select(ProcedimentoDaClinica.De).ToList());
    }

    [HttpGet("{procedimentoId:guid}")]
    [ProducesResponseType<ProcedimentoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(Guid procedimentoId, CancellationToken cancellationToken)
    {
        var procedimento = await contexto.Procedimentos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == procedimentoId, cancellationToken);
        return procedimento is null ? NotFound() : Ok(ProcedimentoDaClinica.De(procedimento));
    }

    [HttpPost]
    [ProducesResponseType<ProcedimentoDaClinica>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Criar(CadastroDoProcedimento cadastro, CancellationToken cancellationToken)
    {
        if (!await ClinicaExisteAsync(cancellationToken))
        {
            return NotFound();
        }

        var procedimento = Procedimento.Criar(cadastro.Nome, cadastro.Descricao, cadastro.Preco.ParaPreco(), cadastro.DuracaoEmMinutos);
        if (await NomeEmUsoAsync(procedimento.Nome, outroQue: null, cancellationToken))
        {
            return NomeRepetido();
        }

        contexto.Procedimentos.Add(procedimento);
        await contexto.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(
            nameof(Obter),
            new { clinicaId = tenant.ClinicaId, procedimentoId = procedimento.Id },
            ProcedimentoDaClinica.De(procedimento));
    }

    [HttpPut("{procedimentoId:guid}")]
    [ProducesResponseType<ProcedimentoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Editar(Guid procedimentoId, CadastroDoProcedimento cadastro, CancellationToken cancellationToken)
    {
        var procedimento = await contexto.Procedimentos.SingleOrDefaultAsync(p => p.Id == procedimentoId, cancellationToken);
        if (procedimento is null)
        {
            return NotFound();
        }

        procedimento.Atualizar(cadastro.Nome, cadastro.Descricao, cadastro.Preco.ParaPreco(), cadastro.DuracaoEmMinutos);
        if (await NomeEmUsoAsync(procedimento.Nome, outroQue: procedimento.Id, cancellationToken))
        {
            return NomeRepetido();
        }

        await contexto.SaveChangesAsync(cancellationToken);
        return Ok(ProcedimentoDaClinica.De(procedimento));
    }

    /// <summary>O agente deixa de oferecer o procedimento. O cadastro continua, para reativar depois.</summary>
    [HttpPost("{procedimentoId:guid}/desativar")]
    [ProducesResponseType<ProcedimentoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Desativar(Guid procedimentoId, CancellationToken cancellationToken) =>
        AlterarAsync(procedimentoId, p => p.Desativar(), cancellationToken);

    [HttpPost("{procedimentoId:guid}/reativar")]
    [ProducesResponseType<ProcedimentoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Reativar(Guid procedimentoId, CancellationToken cancellationToken) =>
        AlterarAsync(procedimentoId, p => p.Reativar(), cancellationToken);

    private async Task<IActionResult> AlterarAsync(Guid procedimentoId, Action<Procedimento> alterar, CancellationToken cancellationToken)
    {
        var procedimento = await contexto.Procedimentos.SingleOrDefaultAsync(p => p.Id == procedimentoId, cancellationToken);
        if (procedimento is null)
        {
            return NotFound();
        }

        alterar(procedimento);
        await contexto.SaveChangesAsync(cancellationToken);
        return Ok(ProcedimentoDaClinica.De(procedimento));
    }

    // O agente procura procedimentos pelo nome: dois com o mesmo nome na clínica confundiriam a busca.
    private Task<bool> NomeEmUsoAsync(string nome, Guid? outroQue, CancellationToken cancellationToken)
    {
        var nomeMinusculo = nome.ToLowerInvariant();
        return contexto.Procedimentos.AnyAsync(p => p.Nome.ToLower() == nomeMinusculo && p.Id != outroQue, cancellationToken);
    }

    private ObjectResult NomeRepetido() =>
        Problem(statusCode: StatusCodes.Status409Conflict, title: "Já existe um procedimento com este nome nesta clínica.");

    private Task<bool> ClinicaExisteAsync(CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        return contexto.Clinicas.AnyAsync(c => c.Id == clinicaId, cancellationToken);
    }
}
