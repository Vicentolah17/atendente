using System.Net;
using System.Text.Json.Nodes;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.WhatsApp;

// Grava num Postgres de verdade (container). Cada teste usa wamids próprios, então um não enxerga o outro.
[Collection(ApiCollection.Nome)]
public class WhatsAppWebhookRecebimentoTests(ApiComPostgresFactory api)
{
    [Fact]
    public async Task Receber_MensagemDeTexto_GravaNaFilaComoPendente()
    {
        var wamid = NovoWamid();
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto(wamid, "Quero agendar"));

        var resposta = await Enviar(webhook);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var gravada = Assert.Single(await BuscarNaFila(wamid));
        Assert.Equal(StatusMensagemEntrada.Pendente, gravada.Status);
        Assert.Equal(0, gravada.Tentativas);
        Assert.Equal("Quero agendar", JsonNode.Parse(gravada.PayloadBruto)!["messages"]![0]!["text"]!["body"]!.GetValue<string>());
    }

    [Fact]
    public async Task Receber_MesmoWebhookDuasVezes_GravaUmaVezSo()
    {
        var wamid = NovoWamid();
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto(wamid));

        var primeira = await Enviar(webhook);
        var reenvio = await Enviar(webhook);

        Assert.Equal(HttpStatusCode.OK, primeira.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reenvio.StatusCode);
        Assert.Single(await BuscarNaFila(wamid));
    }

    [Fact]
    public async Task Receber_ReenviosAoMesmoTempo_GravaUmaVezSo()
    {
        var wamid = NovoWamid();
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto(wamid));

        var respostas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Enviar(webhook)));

        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Single(await BuscarNaFila(wamid));
    }

    [Fact]
    public async Task Receber_VariasMensagensNoMesmoWebhook_GravaTodas()
    {
        var wamids = new[] { NovoWamid(), NovoWamid(), NovoWamid() };
        var webhook = WebhookDeTeste.ComMensagens(wamids.Select(w => WebhookDeTeste.MensagemDeTexto(w)).ToArray());

        var resposta = await Enviar(webhook);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(3, (await BuscarNaFila(wamids)).Count);
    }

    [Fact]
    public async Task Receber_WebhookComUmaMensagemNovaEUmaRepetida_GravaSoANova()
    {
        var repetido = NovoWamid();
        var novo = NovoWamid();
        await Enviar(WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto(repetido)));

        var resposta = await Enviar(WebhookDeTeste.ComMensagens(
            WebhookDeTeste.MensagemDeTexto(repetido),
            WebhookDeTeste.MensagemDeTexto(novo)));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(2, (await BuscarNaFila(repetido, novo)).Count);
    }

    [Fact]
    public async Task Receber_SoStatusDeEntrega_Retorna200SemGravar()
    {
        var wamid = NovoWamid();

        var resposta = await Enviar(WebhookDeTeste.ComStatusDeEntrega(wamid));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Empty(await BuscarNaFila(wamid));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{nao e json")]
    public async Task Receber_JsonInvalidoComAssinaturaValida_Retorna400(string corpo)
    {
        var resposta = await Enviar(corpo);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    private async Task<HttpResponseMessage> Enviar(string corpo)
    {
        using var client = api.CreateClient();
        return await WebhookDeTeste.EnviarAsync(client, corpo, WebhookDeTeste.Assinar(corpo));
    }

    private async Task<List<MensagemEntrada>> BuscarNaFila(params string[] wamids)
    {
        await using var escopo = api.Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return await contexto.MensagensEntrada
            .Where(m => wamids.Contains(m.Wamid))
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private static string NovoWamid() => $"wamid.teste-{Guid.NewGuid():N}";
}
