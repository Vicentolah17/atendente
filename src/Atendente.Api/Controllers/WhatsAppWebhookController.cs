using System.Security.Cryptography;
using System.Text;
using Atendente.Api.Filters;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Atendente.Api.Controllers;

[ApiController]
[Route("webhooks/whatsapp")]
public sealed class WhatsAppWebhookController(
    IOptions<WhatsAppOptions> opcoes,
    ILogger<WhatsAppWebhookController> logger) : ControllerBase
{
    private const string ModoInscricao = "subscribe";

    /// <summary>
    /// Chamado pela Meta uma vez, ao cadastrar o webhook no app: confirma que a URL é nossa
    /// devolvendo o challenge quando o verify token confere.
    /// </summary>
    [HttpGet]
    public IActionResult Verificar(
        [FromQuery(Name = "hub.mode")] string? modo,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        if (modo != ModoInscricao || string.IsNullOrEmpty(challenge) || !VerifyTokenConfere(verifyToken))
        {
            logger.LogWarning("Verificação do webhook recusada. Modo recebido: {Modo}", modo);
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        logger.LogInformation("Webhook do WhatsApp verificado pela Meta");
        return Content(challenge, "text/plain");
    }

    /// <summary>
    /// Recebe as notificações da Meta. Só chega aqui o que passou pela validação da assinatura.
    /// </summary>
    [HttpPost]
    [ServiceFilter<ValidarAssinaturaWhatsAppFilter>]
    public IActionResult Receber() => Ok();

    // Comparação em tempo constante: o tempo de resposta não revela quantos caracteres acertaram.
    private bool VerifyTokenConfere(string? verifyToken) =>
        verifyToken is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(verifyToken),
            Encoding.UTF8.GetBytes(opcoes.Value.VerifyToken));
}
