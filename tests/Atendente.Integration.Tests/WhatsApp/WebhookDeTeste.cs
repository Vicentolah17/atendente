using System.Security.Cryptography;
using System.Text;

namespace Atendente.Integration.Tests.WhatsApp;

/// <summary>
/// Monta webhooks no formato da Meta, com dados fictícios, e os assina como a Meta assinaria.
/// </summary>
internal static class WebhookDeTeste
{
    public const string Rota = "/webhooks/whatsapp";
    public const string HeaderAssinatura = "X-Hub-Signature-256";
    public const string PhoneNumberId = "123456789012345";

    public static string Assinar(string corpo, string secret = ApiFactory.AppSecret) =>
        "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(corpo)));

    public static async Task<HttpResponseMessage> EnviarAsync(HttpClient client, string corpo, string? assinatura)
    {
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, Rota)
        {
            Content = new StringContent(corpo, Encoding.UTF8, "application/json"),
        };

        if (assinatura is not null)
        {
            requisicao.Headers.TryAddWithoutValidation(HeaderAssinatura, assinatura);
        }

        return await client.SendAsync(requisicao, TestContext.Current.CancellationToken);
    }

    public const string Remetente = "5563900000001";

    public static string MensagemDeTexto(string wamid, string texto = "Oi, queria marcar uma consulta", string remetente = Remetente) =>
        $$$"""{"from":"{{{remetente}}}","id":"{{{wamid}}}","timestamp":"1765200000","type":"text","text":{"body":"{{{texto}}}"}}""";

    /// <summary>Um webhook com uma entry e uma change, levando as mensagens dadas.</summary>
    public static string ComMensagens(params string[] mensagens) => ComMensagensDoNumero(PhoneNumberId, mensagens);

    /// <summary>Como <see cref="ComMensagens"/>, mas recebido por outro número de clínica.</summary>
    public static string ComMensagensDoNumero(string phoneNumberId, params string[] mensagens) =>
        $$"""
        {"object":"whatsapp_business_account","entry":[{"id":"100000000000001","changes":[{"value":{
          "messaging_product":"whatsapp",
          "metadata":{"display_phone_number":"556330000000","phone_number_id":"{{phoneNumberId}}"},
          "contacts":[{"profile":{"name":"Paciente Ficticio"},"wa_id":"5563900000001"}],
          "messages":[{{string.Join(",", mensagens)}}]
        },"field":"messages"}]}]}
        """;

    /// <summary>Webhook de status de entrega: traz statuses, não messages.</summary>
    public static string ComStatusDeEntrega(string wamid, string status = "delivered") =>
        ComStatus(StatusDeEntrega(wamid, status));

    /// <summary>Webhook de status com os itens dados (veja <see cref="StatusDeEntrega"/>).</summary>
    public static string ComStatus(params string[] status) => ComStatusDoNumero(PhoneNumberId, status);

    /// <summary>Como <see cref="ComStatus"/>, mas de outro número de clínica.</summary>
    public static string ComStatusDoNumero(string phoneNumberId, params string[] status) =>
        $$"""
        {"object":"whatsapp_business_account","entry":[{"id":"100000000000001","changes":[{"value":{
          "messaging_product":"whatsapp",
          "metadata":{"display_phone_number":"556330000000","phone_number_id":"{{phoneNumberId}}"},
          "statuses":[{{string.Join(",", status)}}]
        },"field":"messages"}]}]}
        """;

    public static string StatusDeEntrega(string wamid, string status, string? errosJson = null) =>
        $$$"""{"id":"{{{wamid}}}","status":"{{{status}}}","timestamp":"1765200000","recipient_id":"5563900000001"{{{(errosJson is null ? "" : ",\"errors\":" + errosJson)}}}}""";
}
