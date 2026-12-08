using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Atendente.Api.Filters;
using Atendente.Application.Mensageria;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Atendente.Api.Controllers;

[ApiController]
[Route("webhooks/whatsapp")]
public sealed class WhatsAppWebhookController(
    IOptions<WhatsAppOptions> opcoes,
    FilaDeEntrada fila,
    IAtualizarStatusMensagem atualizarStatus,
    TimeProvider relogio,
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
    /// Grava cada mensagem na fila e responde na hora: quem responde o paciente é o worker.
    /// Status de entrega (enviada, entregue, lida, falhou) são gravados direto, por serem só uma atualização.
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

        var mensagens = NotificacaoWebhook.ExtrairMensagens(notificacao);
        var agora = relogio.GetUtcNow();
        var novas = 0;

        foreach (var mensagem in mensagens)
        {
            var entrada = MensagemEntrada.Criar(mensagem.Wamid, mensagem.Payload, agora);

            if (await fila.EnfileirarAsync(entrada, cancellationToken))
            {
                novas++;
            }
            else
            {
                logger.LogInformation("Mensagem {Wamid} já estava na fila: reenvio da Meta ignorado", mensagem.Wamid);
            }
        }

        if (mensagens.Count > 0)
        {
            logger.LogInformation(
                "Webhook do WhatsApp recebido: {Mensagens} mensagens, {Novas} novas na fila", mensagens.Count, novas);
        }

        foreach (var status in NotificacaoWebhook.ExtrairStatus(notificacao))
        {
            await atualizarStatus.ExecutarAsync(status, cancellationToken);
        }

        return Ok();
    }

    // Comparação em tempo constante: o tempo de resposta não revela quantos caracteres acertaram.
    private bool VerifyTokenConfere(string? verifyToken) =>
        verifyToken is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(verifyToken),
            Encoding.UTF8.GetBytes(opcoes.Value.VerifyToken));
}
