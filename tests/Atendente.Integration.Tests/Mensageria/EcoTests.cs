using System.Net;
using System.Text.Json.Nodes;
using Atendente.Application;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.WhatsApp.CloudApi;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

// O caminho inteiro do lado de cá: fila no Postgres → worker → eco → cliente da Cloud API.
// Só a Meta é falsa.
[Collection(ApiCollection.Nome)]
public class EcoTests(ApiComPostgresFactory postgres)
{
    private const string RespostaDeSucesso =
        """{"messaging_product":"whatsapp","contacts":[{"input":"5563900000001","wa_id":"5563900000001"}],"messages":[{"id":"wamid.eco-0001"}]}""";

    [Fact]
    public async Task ProcessarProximaAsync_MensagemDeTexto_MandaOMesmoTextoDeVoltaPelaCloudApi()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);
        var fila = await CriarFilaComEco(meta);
        var wamid = await fila.EnfileirarAsync("Vocês atendem sábado?", remetente: WebhookDeTeste.Remetente);

        await fila.Servicos.GetRequiredService<ProcessadorDaFila>().ProcessarProximaAsync(TestContext.Current.CancellationToken);

        Assert.Equal($"https://graph.facebook.com/v26.0/{WebhookDeTeste.PhoneNumberId}/messages", meta.Url?.ToString());
        var corpo = JsonNode.Parse(meta.Corpo!)!;
        Assert.Equal("5563900000001", corpo["to"]!.GetValue<string>());
        Assert.Equal("Vocês atendem sábado?", corpo["text"]!["body"]!.GetValue<string>());
        Assert.Equal(StatusMensagemEntrada.Processada, (await fila.BuscarAsync(wamid)).Status);
    }

    [Fact]
    public async Task ProcessarProximaAsync_MensagemDaClinica_EnviaComOTokenDelaEGravaARespostaNela()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);
        var fila = await CriarFilaComEco(meta);
        await fila.EnfileirarAsync("Oi");

        await fila.Servicos.GetRequiredService<ProcessadorDaFila>().ProcessarProximaAsync(TestContext.Current.CancellationToken);

        // O token saiu do banco, descriptografado, e não da configuração.
        Assert.Equal($"Bearer {ClinicasDeTeste.Token}", meta.Autorizacao);

        await using var escopo = fila.CriarEscopoDaClinica();
        var resposta = await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("wamid.eco-0001", resposta.Wamid);
        Assert.Equal(fila.ClinicaId, resposta.ClinicaId);
    }

    [Fact]
    public async Task ProcessarProximaAsync_MetaRecusaOEnvio_MensagemVoltaParaAFilaComOMotivo()
    {
        var meta = new MetaFalsa(
            HttpStatusCode.BadRequest,
            """{"error":{"message":"Recipient phone number not in allowed list","type":"OAuthException","code":131030,"fbtrace_id":"Aficticio"}}""");
        var fila = await CriarFilaComEco(meta);
        var wamid = await fila.EnfileirarAsync("Oi");

        await fila.Servicos.GetRequiredService<ProcessadorDaFila>().ProcessarProximaAsync(TestContext.Current.CancellationToken);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, gravada.Status);
        Assert.Contains("131030", gravada.UltimoErro);
    }

    private Task<FilaDeTeste> CriarFilaComEco(MetaFalsa meta) =>
        FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddHttpClient<IWhatsAppGateway, WhatsAppCloudApiClient>()
                .ConfigurePrimaryHttpMessageHandler(() => meta);
        });
}
