using Atendente.Api.Autenticacao;
using Atendente.Domain.Agendamento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// Os pedidos de agendamento registrados pelo agente. A recepção combina o horário com o paciente
/// fora do sistema e depois confirma ou cancela o pedido aqui.
/// </summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/solicitacoes")]
public sealed class SolicitacoesController(AppDbContext contexto, TimeProvider relogio) : ControllerBase
{
    /// <summary>As mais recentes primeiro. Filtra pelo status, se informado (Pendente é o que a recepção precisa ver).</summary>
    [HttpGet]
    [ProducesResponseType<Pagina<SolicitacaoDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<Pagina<SolicitacaoDaClinica>> Listar(
        [FromQuery] PedidoDePagina paginacao, [FromQuery] StatusSolicitacao? status, CancellationToken cancellationToken)
    {
        var solicitacoes = contexto.SolicitacoesAgendamento.AsNoTracking();
        if (status is { } filtro)
        {
            solicitacoes = solicitacoes.Where(s => s.Status == filtro);
        }

        return solicitacoes
            .Join(contexto.Pacientes, s => s.PacienteId, p => p.Id, (s, p) => new { Solicitacao = s, Paciente = p })
            .OrderByDescending(x => x.Solicitacao.CriadaEm)
            .ThenByDescending(x => x.Solicitacao.Id)
            .Select(x => new SolicitacaoDaClinica(
                x.Solicitacao.Id,
                new PacienteResumido(x.Paciente.Id, x.Paciente.Telefone, x.Paciente.Nome),
                x.Solicitacao.ConversaId,
                x.Solicitacao.Procedimento,
                x.Solicitacao.DataPreferida,
                x.Solicitacao.Periodo,
                x.Solicitacao.Observacao,
                x.Solicitacao.Status,
                x.Solicitacao.CriadaEm,
                x.Solicitacao.AtualizadaEm))
            .PaginarAsync(paginacao, cancellationToken);
    }

    /// <summary>A recepção combinou o horário com o paciente.</summary>
    [HttpPost("{solicitacaoId:guid}/confirmar")]
    [ProducesResponseType<SolicitacaoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<SolicitacaoDaClinica>> Confirmar(Guid solicitacaoId, CancellationToken cancellationToken) =>
        ConcluirAsync(solicitacaoId, s => s.Confirmar(relogio.GetUtcNow()), cancellationToken);

    /// <summary>O pedido não vai acontecer: o paciente desistiu ou não houve horário.</summary>
    [HttpPost("{solicitacaoId:guid}/cancelar")]
    [ProducesResponseType<SolicitacaoDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<SolicitacaoDaClinica>> Cancelar(Guid solicitacaoId, CancellationToken cancellationToken) =>
        ConcluirAsync(solicitacaoId, s => s.Cancelar(relogio.GetUtcNow()), cancellationToken);

    /// <summary>
    /// Pedido já confirmado ou cancelado volta 409 com o status atual, assim como o pedido que o
    /// agente alterou no mesmo instante: a recepção lê de novo antes de decidir.
    /// </summary>
    private async Task<ActionResult<SolicitacaoDaClinica>> ConcluirAsync(
        Guid solicitacaoId, Action<SolicitacaoAgendamento> concluir, CancellationToken cancellationToken)
    {
        var solicitacao = await contexto.SolicitacoesAgendamento.SingleOrDefaultAsync(s => s.Id == solicitacaoId, cancellationToken);
        if (solicitacao is null)
        {
            return NotFound();
        }

        try
        {
            concluir(solicitacao);
            await contexto.SaveChangesAsync(cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: $"O pedido já está {solicitacao.Status}.");
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "O pedido mudou enquanto era salvo, provavelmente pelo agente. Confira e tente de novo.");
        }

        var paciente = await contexto.Pacientes.AsNoTracking()
            .Where(p => p.Id == solicitacao.PacienteId)
            .Select(p => new PacienteResumido(p.Id, p.Telefone, p.Nome))
            .SingleAsync(cancellationToken);

        return new SolicitacaoDaClinica(
            solicitacao.Id,
            paciente,
            solicitacao.ConversaId,
            solicitacao.Procedimento,
            solicitacao.DataPreferida,
            solicitacao.Periodo,
            solicitacao.Observacao,
            solicitacao.Status,
            solicitacao.CriadaEm,
            solicitacao.AtualizadaEm);
    }
}
