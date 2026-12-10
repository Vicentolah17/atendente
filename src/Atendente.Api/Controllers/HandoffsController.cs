using Atendente.Api.Autenticacao;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>As conversas passadas para a equipe, só leitura, com a situação do aviso à recepção.</summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/handoffs")]
public sealed class HandoffsController(AppDbContext contexto) : ControllerBase
{
    /// <summary>Os mais recentes primeiro. Com abertos=true, só os que ainda estão com a equipe.</summary>
    [HttpGet]
    [ProducesResponseType<Pagina<HandoffDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<Pagina<HandoffDaClinica>> Listar([FromQuery] PedidoDePagina paginacao, [FromQuery] bool? abertos, CancellationToken cancellationToken)
    {
        var handoffs = contexto.Handoffs.AsNoTracking();
        if (abertos is { } filtro)
        {
            handoffs = filtro ? handoffs.Where(h => h.ResolvidoEm == null) : handoffs.Where(h => h.ResolvidoEm != null);
        }

        return handoffs
            .Join(contexto.Pacientes, h => h.PacienteId, p => p.Id, (h, p) => new { Handoff = h, Paciente = p })
            .OrderByDescending(x => x.Handoff.CriadoEm)
            .ThenByDescending(x => x.Handoff.Id)
            .Select(x => new HandoffDaClinica(
                x.Handoff.Id,
                new PacienteResumido(x.Paciente.Id, x.Paciente.Telefone, x.Paciente.Nome),
                x.Handoff.ConversaId,
                x.Handoff.Origem,
                x.Handoff.Motivo,
                x.Handoff.Resumo,
                x.Handoff.CriadoEm,
                x.Handoff.ResolvidoEm,
                x.Handoff.ResolvidoPor,
                x.Handoff.AvisoARecepcao,
                x.Handoff.RecepcaoAvisadaEm))
            .PaginarAsync(paginacao, cancellationToken);
    }
}
