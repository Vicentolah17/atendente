using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Atendente.Api.Autenticacao;

/// <summary>
/// Para rotas com {clinicaId}: define o tenant da requisição a partir da rota. O Admin acessa
/// qualquer clínica; o usuário do papel Clinica, só a dele (outra clínica: 403).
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

        context.HttpContext.RequestServices.GetRequiredService<ITenantContext>().Definir(clinicaId);
        await next();
    }
}
