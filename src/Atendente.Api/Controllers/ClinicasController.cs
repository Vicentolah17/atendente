using Atendente.Api.Autenticacao;
using Atendente.Application.Tenancy;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>Dados de uma clínica. O Admin vê qualquer uma; o usuário da clínica, só a dele.</summary>
[ApiController]
[Authorize]
[ClinicaDaRota]
[Route("clinicas/{clinicaId:guid}")]
public sealed class ClinicasController(AppDbContext contexto, ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<DadosDaClinica>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Obter(CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        var clinica = await contexto.Clinicas
            .AsNoTracking()
            .Where(c => c.Id == clinicaId)
            .Select(c => new DadosDaClinica(c.Id, c.Nome, c.Nicho, c.Status.ToString(), c.FusoHorario, c.CriadaEm))
            .SingleOrDefaultAsync(cancellationToken);

        return clinica is null ? NotFound() : Ok(clinica);
    }

    public sealed record DadosDaClinica(Guid Id, string Nome, string Nicho, string Status, string FusoHorario, DateTimeOffset CriadaEm);
}
