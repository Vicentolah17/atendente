using System.Net;

namespace Atendente.Integration.Tests.WhatsApp;

[Collection(ApiCollection.Nome)]
public class WhatsAppWebhookVerificacaoTests(ApiFactory api)
{
    [Fact]
    public async Task Verificar_ModoEVerifyTokenCorretos_RetornaChallengeEmTextoPuro()
    {
        using var client = api.CreateClient();

        var resposta = await client.GetAsync(
            UrlDeVerificacao("subscribe", ApiFactory.VerifyToken, "1158201444"),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal("text/plain", resposta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("1158201444", await resposta.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("subscribe", "token-errado", "1158201444")]
    [InlineData("subscribe", "", "1158201444")]
    [InlineData("unsubscribe", ApiFactory.VerifyToken, "1158201444")]
    [InlineData("subscribe", ApiFactory.VerifyToken, "")]
    public async Task Verificar_ParametroInvalido_Retorna403(string modo, string verifyToken, string challenge)
    {
        using var client = api.CreateClient();

        var resposta = await client.GetAsync(
            UrlDeVerificacao(modo, verifyToken, challenge),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    }

    [Fact]
    public async Task Verificar_SemParametros_Retorna403()
    {
        using var client = api.CreateClient();

        var resposta = await client.GetAsync("/webhooks/whatsapp", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    }

    private static string UrlDeVerificacao(string modo, string verifyToken, string challenge) =>
        "/webhooks/whatsapp"
        + $"?hub.mode={Uri.EscapeDataString(modo)}"
        + $"&hub.verify_token={Uri.EscapeDataString(verifyToken)}"
        + $"&hub.challenge={Uri.EscapeDataString(challenge)}";
}
