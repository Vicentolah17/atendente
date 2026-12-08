using Atendente.Infrastructure.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Atendente.Api.Filters;

/// <summary>
/// Recusa com 401 o webhook cuja assinatura não confere. Roda antes do model binding porque
/// a assinatura é calculada sobre o corpo bruto, byte a byte, como a Meta enviou.
/// </summary>
public sealed class ValidarAssinaturaWhatsAppFilter(
    AssinaturaWebhook assinatura,
    ILogger<ValidarAssinaturaWhatsAppFilter> logger) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;

        // Permite ler o corpo aqui e de novo depois, no controller.
        request.EnableBuffering();
        using var corpo = new MemoryStream();
        await request.Body.CopyToAsync(corpo, context.HttpContext.RequestAborted);
        request.Body.Position = 0;

        var corpoBruto = corpo.GetBuffer().AsSpan(0, (int)corpo.Length);
        if (!assinatura.EhValida(corpoBruto, request.Headers[AssinaturaWebhook.NomeDoHeader]))
        {
            logger.LogWarning("Webhook do WhatsApp recusado: assinatura ausente ou inválida");
            context.Result = new UnauthorizedResult();
            return;
        }

        await next();
    }
}
