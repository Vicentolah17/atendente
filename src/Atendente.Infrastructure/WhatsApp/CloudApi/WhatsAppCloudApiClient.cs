using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Application.WhatsApp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.WhatsApp.CloudApi;

/// <summary>
/// Envia mensagens pela WhatsApp Cloud API: POST {versão}/{phone-number-id}/messages.
/// O HttpClient chega configurado pela injeção de dependência, com endereço base e token.
/// </summary>
public sealed class WhatsAppCloudApiClient(
    HttpClient http,
    IOptions<WhatsAppOptions> opcoes,
    ILogger<WhatsAppCloudApiClient> logger) : IWhatsAppGateway
{
    public const string EnderecoBase = "https://graph.facebook.com/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<string> EnviarTextoAsync(string destinatario, string texto, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatario);
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(texto.Length, IWhatsAppGateway.TamanhoMaximoTexto, nameof(texto));

        var requisicao = new RequisicaoTexto(To: destinatario, Text: new Texto(texto));
        var caminho = $"{opcoes.Value.GraphApiVersion}/{opcoes.Value.PhoneNumberId}/messages";

        HttpResponseMessage resposta;
        try
        {
            resposta = await http.PostAsJsonAsync(caminho, requisicao, Json, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new FalhaNoEnvioException("Falha de rede ao chamar a Cloud API.", innerException: ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.", innerException: ex);
        }

        using (resposta)
        {
            if (!resposta.IsSuccessStatusCode)
            {
                throw await CriarFalhaAsync(resposta, cancellationToken);
            }

            var corpo = await LerJsonAsync<RespostaEnvio>(resposta, cancellationToken);
            var wamid = corpo?.Messages?.FirstOrDefault()?.Id;
            if (string.IsNullOrWhiteSpace(wamid))
            {
                throw new FalhaNoEnvioException("A Cloud API respondeu sucesso sem o id da mensagem.");
            }

            // Sem número nem texto no log: são dados pessoais do paciente.
            logger.LogInformation("Mensagem {Wamid} enviada pela Cloud API", wamid);
            return wamid;
        }
    }

    private async Task<FalhaNoEnvioException> CriarFalhaAsync(HttpResponseMessage resposta, CancellationToken cancellationToken)
    {
        var erro = (await LerJsonAsync<RespostaErro>(resposta, cancellationToken))?.Error;

        logger.LogWarning(
            "Cloud API recusou o envio: HTTP {StatusCode}, código {CodigoErro}, {MensagemErro} (fbtrace_id {FbtraceId})",
            (int)resposta.StatusCode, erro?.Code, erro?.Message, erro?.FbtraceId);

        return new FalhaNoEnvioException(
            $"A Cloud API recusou o envio: HTTP {(int)resposta.StatusCode}, código {erro?.Code}, {erro?.Message}",
            erro?.Code);
    }

    // Corpo que não é JSON (uma página de erro de proxy, por exemplo) vira null em vez de exceção.
    private static async Task<T?> LerJsonAsync<T>(HttpResponseMessage resposta, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await resposta.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record RequisicaoTexto(string To, Texto Text)
    {
        public string MessagingProduct => "whatsapp";

        public string RecipientType => "individual";

        public string Type => "text";
    }

    private sealed record Texto(string Body)
    {
        public bool PreviewUrl => false;
    }

    private sealed record RespostaEnvio(IReadOnlyList<MensagemCriada>? Messages);

    private sealed record MensagemCriada(string? Id);

    private sealed record RespostaErro(DetalheErro? Error);

    private sealed record DetalheErro(string? Message, string? Type, int? Code, string? FbtraceId);
}
