using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Application.WhatsApp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.WhatsApp.CloudApi;

/// <summary>
/// Envia mensagens (texto e template) pela WhatsApp Cloud API: POST {versão}/{phone-number-id}/messages.
/// Cada clínica tem o próprio número e o próprio token, então o token vai em cada requisição,
/// e não fixo no HttpClient.
/// </summary>
public sealed class WhatsAppCloudApiClient(
    HttpClient http,
    IOptions<WhatsAppOptions> opcoes,
    ICredenciaisWhatsApp credenciais,
    ILogger<WhatsAppCloudApiClient> logger) : IWhatsAppGateway
{
    public const string EnderecoBase = "https://graph.facebook.com/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public async Task<string> EnviarTextoAsync(
        string phoneNumberId, string destinatario, string texto, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatario);
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(texto.Length, IWhatsAppGateway.TamanhoMaximoTexto, nameof(texto));

        return await EnviarAsync(phoneNumberId, new RequisicaoTexto(To: destinatario, Text: new Texto(texto)), cancellationToken);
    }

    public async Task<string> EnviarTemplateAsync(
        string phoneNumberId, string destinatario, TemplateWhatsApp template, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinatario);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(template.Nome);
        ArgumentException.ThrowIfNullOrWhiteSpace(template.Idioma);

        // Formato da Cloud API: componente "body" com as variáveis, na ordem, como parâmetros de texto.
        var componentes = template.ParametrosDoCorpo.Count == 0
            ? []
            : new[] { new Componente("body", [.. template.ParametrosDoCorpo.Select(p => new Parametro(p))]) };
        var corpo = new RequisicaoTemplate(
            To: destinatario,
            Template: new Template(template.Nome, new Idioma(template.Idioma), componentes));

        return await EnviarAsync(phoneNumberId, corpo, cancellationToken);
    }

    /// <summary>POST no /messages do número, com o token da clínica dona dele. Devolve o wamid.</summary>
    private async Task<string> EnviarAsync<TCorpo>(string phoneNumberId, TCorpo corpo, CancellationToken cancellationToken)
    {
        var credencial = await credenciais.ObterAsync(phoneNumberId, cancellationToken);

        using var requisicao = new HttpRequestMessage(
            HttpMethod.Post, $"{opcoes.Value.GraphApiVersion}/{credencial.PhoneNumberId}/messages")
        {
            Content = JsonContent.Create(corpo, options: Json),
        };
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credencial.AccessToken);

        HttpResponseMessage resposta;
        try
        {
            resposta = await http.SendAsync(requisicao, cancellationToken);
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

            var lida = await LerJsonAsync<RespostaEnvio>(resposta, cancellationToken);
            var wamid = lida?.Messages?.FirstOrDefault()?.Id;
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

    private sealed record RequisicaoTemplate(string To, Template Template)
    {
        public string MessagingProduct => "whatsapp";

        public string RecipientType => "individual";

        public string Type => "template";
    }

    private sealed record Template(string Name, Idioma Language, IReadOnlyList<Componente> Components);

    private sealed record Idioma(string Code);

    private sealed record Componente(string Type, IReadOnlyList<Parametro> Parameters);

    private sealed record Parametro(string Text)
    {
        public string Type => "text";
    }

    private sealed record RespostaEnvio(IReadOnlyList<MensagemCriada>? Messages);

    private sealed record MensagemCriada(string? Id);

    private sealed record RespostaErro(DetalheErro? Error);

    private sealed record DetalheErro(string? Message, string? Type, int? Code, string? FbtraceId);
}
