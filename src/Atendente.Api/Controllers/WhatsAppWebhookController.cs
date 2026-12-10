using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Atendente.Api.Filters;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Atendente.Api.Controllers;

// A Meta não manda token: a origem é provada pelo verify token e pela assinatura de cada notificação.
[ApiController]
[AllowAnonymous]
[Route("webhooks/whatsapp")]
public sealed class WhatsAppWebhookController(
    IOptions<WhatsAppOptions> opcoes,
    ReceptorDoWebhook receptor,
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
    /// O receptor descobre a clínica pelo número, grava cada mensagem na fila e os status de entrega,
    /// e a resposta sai na hora: quem responde o paciente é o worker.
    /// </summary>
    [HttpPost]
    [ServiceFilter<ValidarAssinaturaWhatsAppFilter>]
    public async Task<IActionResult> Receber(CancellationToken cancellationToken)
    {
        JsonNode? notificacao;
        try
        {
            // O filtro de assinatura já leu o corpo e o deixou pronto para ser lido de novo.
            notificacao = await JsonNode.ParseAsync(Request.Body, cancellationToken: cancellationToken);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Webhook do WhatsApp com JSON inválido");
            return BadRequest();
        }

        await receptor.ReceberAsync(notificacao, cancellationToken);
        return Ok();
    }

    // Comparação em tempo constante: o tempo de resposta não revela quantos caracteres acertaram.
    private bool VerifyTokenConfere(string? verifyToken) =>
        verifyToken is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(verifyToken),
            Encoding.UTF8.GetBytes(opcoes.Value.VerifyToken));
}
