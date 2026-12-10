using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Api.Autenticacao;

/// <summary>
/// Para rotas com {clinicaId}: define o tenant da requisição a partir da rota. O Admin acessa
/// qualquer clínica; o usuário do papel Clinica, só a dele (outra clínica: 403). Clínica que
/// não existe: 404, antes de chegar à ação.
/// </summary>
/// <remarks>
/// Depois deste filtro, toda consulta da requisição passa pelo filtro de clínica do EF Core,
/// como nas mensagens do worker.
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ClinicaDaRotaAttribute : Attribute, IAsyncActionFilter
{
    public const string ParametroDaRota = "clinicaId";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.RouteData.Values.TryGetValue(ParametroDaRota, out var valor)
            || !Guid.TryParse(valor?.ToString(), out var clinicaId))
        {
            context.Result = new NotFoundResult();
            return;
        }

        var usuario = context.HttpContext.User;
        var permitido = usuario.LerPapel() switch
        {
            Papel.Admin => true,
            Papel.Clinica => usuario.LerClinicaId() == clinicaId,
            _ => false,
        };

        if (!permitido)
        {
            context.Result = new ForbidResult();
            return;
        }

        var servicos = context.HttpContext.RequestServices;
        if (!await servicos.GetRequiredService<AppDbContext>().Clinicas.AnyAsync(c => c.Id == clinicaId, context.HttpContext.RequestAborted))
        {
            context.Result = new NotFoundResult();
            return;
        }

        servicos.GetRequiredService<ITenantContext>().Definir(clinicaId);
        await next();
    }
}
