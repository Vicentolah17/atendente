using Atendente.Api.Autenticacao;
using Atendente.Application.Privacidade;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// Os pacientes (leads) de uma clínica. O Admin e a própria clínica consultam e, a pedido do
/// paciente, apagam os dados dele.
/// </summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/pacientes")]
public sealed class PacientesController(AppDbContext contexto, IExcluirDadosDoPaciente excluirDados) : ControllerBase
{
    /// <summary>Os mais recentes primeiro. Filtra pela etapa do funil, se informada.</summary>
    [HttpGet]
    [ProducesResponseType<Pagina<PacienteDaClinica>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<Pagina<PacienteDaClinica>> Listar([FromQuery] PedidoDePagina paginacao, [FromQuery] EtapaFunil? etapa, CancellationToken cancellationToken)
    {
        // O filtro de clínica do EF Core já restringe à clínica da rota, aqui e em todas as consultas.
        var pacientes = contexto.Pacientes.AsNoTracking();
        if (etapa is { } filtro)
        {
            pacientes = pacientes.Where(p => p.EtapaNoFunil == filtro);
        }

        return pacientes
            .OrderByDescending(p => p.PrimeiroContatoEm)
            .ThenByDescending(p => p.Id)
            .Select(p => new PacienteDaClinica(
                p.Id, p.Telefone, p.Nome, p.Origem, p.EtapaNoFunil, p.Interesse, p.Urgencia, p.PrimeiroContatoEm, p.AvisoDePrivacidadeAceitoEm))
            .PaginarAsync(paginacao, cancellationToken);
    }

    [HttpGet("{pacienteId:guid}")]
    [ProducesResponseType<PacienteDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(Guid pacienteId, CancellationToken cancellationToken)
    {
        var paciente = await contexto.Pacientes
            .AsNoTracking()
            .Where(p => p.Id == pacienteId)
            .Select(p => new PacienteDaClinica(
                p.Id, p.Telefone, p.Nome, p.Origem, p.EtapaNoFunil, p.Interesse, p.Urgencia, p.PrimeiroContatoEm, p.AvisoDePrivacidadeAceitoEm))
            .SingleOrDefaultAsync(cancellationToken);

        return paciente is null ? NotFound() : Ok(paciente);
    }

    /// <summary>
    /// Apaga de vez o paciente e tudo o que é dele (LGPD, direito de eliminação). Antes, os meses
    /// já terminados são fechados, para o relatório deles não mudar.
    /// </summary>
    [HttpDelete("{pacienteId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Excluir(Guid pacienteId, CancellationToken cancellationToken)
    {
        try
        {
            return await excluirDados.ExecutarAsync(pacienteId, MotivoDaExclusao.PedidoDoPaciente, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (DbUpdateConcurrencyException)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "O paciente escreveu enquanto os dados eram apagados. O cadastro e a conversa continuam; tente de novo.");
        }
    }
}
