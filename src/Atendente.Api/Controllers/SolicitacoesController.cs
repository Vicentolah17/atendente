using Atendente.Api.Autenticacao;
using Atendente.Domain.Agendamento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>Os pedidos de agendamento registrados pelo agente, só leitura, para a recepção confirmar.</summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/solicitacoes")]
public sealed class SolicitacoesController(AppDbContext contexto) : ControllerBase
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
}
