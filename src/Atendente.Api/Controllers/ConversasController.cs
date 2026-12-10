using Atendente.Api.Autenticacao;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// As conversas de uma clínica e as mensagens de cada uma, só leitura. É por aqui que a equipe lê
/// o que o paciente conversou com o agente antes de assumir um handoff.
/// </summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/conversas")]
public sealed class ConversasController(AppDbContext contexto) : ControllerBase
{
    /// <summary>A última mensagem do paciente mais recente primeiro. Filtra pelo estado, se informado.</summary>
    [HttpGet]
    [ProducesResponseType<Pagina<ConversaDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<Pagina<ConversaDaClinica>> Listar([FromQuery] PedidoDePagina paginacao, [FromQuery] EstadoConversa? estado, CancellationToken cancellationToken)
    {
        var conversas = contexto.Conversas.AsNoTracking();
        if (estado is { } filtro)
        {
            conversas = conversas.Where(c => c.Estado == filtro);
        }

        return conversas
            .Join(contexto.Pacientes, c => c.PacienteId, p => p.Id, (c, p) => new { Conversa = c, Paciente = p })
            .OrderByDescending(x => x.Conversa.JanelaAbertaAte ?? x.Conversa.IniciadaEm)
            .ThenByDescending(x => x.Conversa.Id)
            .Select(x => new ConversaDaClinica(
                x.Conversa.Id,
                new PacienteResumido(x.Paciente.Id, x.Paciente.Telefone, x.Paciente.Nome),
                x.Conversa.Estado,
                x.Conversa.IniciadaEm,
                x.Conversa.JanelaAbertaAte,
                x.Conversa.TransferidaParaHumanoEm))
            .PaginarAsync(paginacao, cancellationToken);
    }

    /// <summary>A conversa, o resumo feito pelo agente e todas as mudanças de estado.</summary>
    [HttpGet("{conversaId:guid}")]
    [ProducesResponseType<DetalhesDaConversa>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(Guid conversaId, CancellationToken cancellationToken)
    {
        var conversa = await contexto.Conversas
            .AsNoTracking()
            .Include(c => c.Transicoes)
            .SingleOrDefaultAsync(c => c.Id == conversaId, cancellationToken);
        if (conversa is null)
        {
            return NotFound();
        }

        var paciente = await contexto.Pacientes
            .AsNoTracking()
            .Where(p => p.Id == conversa.PacienteId)
            .Select(p => new PacienteResumido(p.Id, p.Telefone, p.Nome))
            .SingleAsync(cancellationToken);

        return Ok(new DetalhesDaConversa(
            conversa.Id,
            paciente,
            conversa.Estado,
            conversa.IniciadaEm,
            conversa.JanelaAbertaAte,
            conversa.TransferidaParaHumanoEm,
            conversa.Resumo,
            [.. conversa.Transicoes
                .OrderBy(t => t.OcorreuEm)
                .ThenBy(t => t.Id)
                .Select(t => new TransicaoDaConversa(t.De, t.Para, t.Motivo, t.Detalhe, t.OcorreuEm))]));
    }

    /// <summary>As mensagens da conversa em ordem, da primeira para a última.</summary>
    [HttpGet("{conversaId:guid}/mensagens")]
    [ProducesResponseType<Pagina<MensagemDaConversa>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Mensagens(Guid conversaId, [FromQuery] PedidoDePagina paginacao, CancellationToken cancellationToken)
    {
        if (!await contexto.Conversas.AnyAsync(c => c.Id == conversaId, cancellationToken))
        {
            return NotFound();
        }

        var mensagens = await contexto.Mensagens
            .AsNoTracking()
            .Where(m => m.ConversaId == conversaId)
            .OrderBy(m => m.CriadaEm)
            .ThenBy(m => m.Id)
            .Select(m => new MensagemDaConversa(m.Id, m.Direcao, m.Tipo, m.Conteudo, m.StatusEntrega, m.CriadaEm))
            .PaginarAsync(paginacao, cancellationToken);

        return Ok(mensagens);
    }
}
