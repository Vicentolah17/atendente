using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Atendente.Integration.Tests.WhatsApp;

[Collection(ApiCollection.Nome)]
public class WhatsAppWebhookAssinaturaTests(ApiFactory api)
{
    private const string Rota = "/webhooks/whatsapp";
    private const string Header = "X-Hub-Signature-256";
    private const string Payload = """{"object":"whatsapp_business_account","entry":[]}""";

    [Fact]
    public async Task Receber_AssinaturaValida_Retorna200()
    {
        var resposta = await Enviar(Payload, Assinar(Payload, ApiFactory.AppSecret));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Receber_AssinaturaEmMaiusculas_Retorna200()
    {
        var resposta = await Enviar(Payload, Assinar(Payload, ApiFactory.AppSecret).ToUpperInvariant().Replace("SHA256=", "sha256="));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Fact]
    public async Task Receber_SemHeaderDeAssinatura_Retorna401()
    {
        var resposta = await Enviar(Payload, assinatura: null);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Receber_AssinadoComOutroSecret_Retorna401()
    {
        var resposta = await Enviar(Payload, Assinar(Payload, "secret-de-outro-app"));

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Receber_CorpoAlteradoDepoisDeAssinado_Retorna401()
    {
        var assinaturaDoOriginal = Assinar(Payload, ApiFactory.AppSecret);

        var resposta = await Enviar(Payload.Replace("[]", "[{}]"), assinaturaDoOriginal);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha256=nao-e-hexadecimal")]
    [InlineData("sha1=0123456789abcdef0123456789abcdef01234567")]
    [InlineData("sha256=0123456789abcdef")]
    public async Task Receber_HeaderMalFormado_Retorna401(string assinatura)
    {
        var resposta = await Enviar(Payload, assinatura);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    private async Task<HttpResponseMessage> Enviar(string corpo, string? assinatura)
    {
        using var client = api.CreateClient();
        using var requisicao = new HttpRequestMessage(HttpMethod.Post, Rota)
        {
            Content = new StringContent(corpo, Encoding.UTF8, "application/json"),
        };

        if (assinatura is not null)
        {
            requisicao.Headers.TryAddWithoutValidation(Header, assinatura);
        }

        return await client.SendAsync(requisicao, TestContext.Current.CancellationToken);
    }

    private static string Assinar(string corpo, string secret) =>
        "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(corpo)));
}
