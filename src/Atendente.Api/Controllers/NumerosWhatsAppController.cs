using Atendente.Api.Autenticacao;
using Atendente.Api.Filters;
using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Controllers;

/// <summary>
/// Os números do WhatsApp Business de uma clínica (Admin). O token chega em texto, é guardado
/// criptografado e nunca volta nas respostas.
/// </summary>
[ApiController]
[Authorize(Roles = nameof(Papel.Admin))]
[ClinicaDaRota]
[ErrosDeValidacaoDoDominio]
[Route("clinicas/{" + ClinicaDaRotaAttribute.ParametroDaRota + ":guid}/numeros-whatsapp")]
public sealed class NumerosWhatsAppController(AppDbContext contexto, ITenantContext tenant, ProtetorDeToken protetor) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<NumeroDaClinica>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Adicionar(NovoNumeroWhatsApp novo, CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        var clinica = await contexto.Clinicas.Include(c => c.NumerosWhatsApp).SingleOrDefaultAsync(c => c.Id == clinicaId, cancellationToken);
        if (clinica is null)
        {
            return NotFound();
        }

        var phoneNumberId = novo.PhoneNumberId.Trim();

        // Um número da Meta atende uma clínica só: é por ele que o webhook descobre a clínica.
        if (await contexto.NumerosWhatsApp.AnyAsync(n => n.PhoneNumberId == phoneNumberId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Este número já está ligado a uma clínica.");
        }

        var numero = clinica.AdicionarNumeroWhatsApp(phoneNumberId, novo.WabaId.Trim(), protetor.Proteger(novo.AccessToken.Trim()));
        contexto.NumerosWhatsApp.Add(numero);
        await contexto.SaveChangesAsync(cancellationToken);

        return Created($"/clinicas/{clinicaId}", new NumeroDaClinica(numero.PhoneNumberId, numero.WabaId));
    }

    /// <summary>Troca o token de um número, como quando o token da Meta expira ou é revogado.</summary>
    [HttpPut("{phoneNumberId}/token")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> TrocarToken(string phoneNumberId, NovoToken novo, CancellationToken cancellationToken)
    {
        var clinicaId = tenant.ClinicaId;
        var numero = await contexto.NumerosWhatsApp
            .SingleOrDefaultAsync(n => n.ClinicaId == clinicaId && n.PhoneNumberId == phoneNumberId, cancellationToken);
        if (numero is null)
        {
            return NotFound();
        }

        numero.TrocarToken(protetor.Proteger(novo.AccessToken.Trim()));
        await contexto.SaveChangesAsync(cancellationToken);

        return NoContent();
    }
}
