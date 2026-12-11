using System.Net;
using System.Text.Json.Nodes;
using Atendente.Application;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.WhatsApp.CloudApi;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agente;

// O caminho inteiro do lado de cá: fila no Postgres → worker → agente → cliente da Cloud API.
// Só a IA e a Meta são falsas.
[Collection(ApiCollection.Nome)]
public class AgenteNoArTests(ApiComPostgresFactory postgres)
{
    private const string RespostaDaMeta =
        """{"messaging_product":"whatsapp","contacts":[{"input":"5563900000001","wa_id":"5563900000001"}],"messages":[{"id":"wamid.agente-resposta"}]}""";

    private const string RecusaDaMeta =
        """{"error":{"message":"Recipient phone number not in allowed list","type":"OAuthException","code":131030,"fbtrace_id":"Aficticio"}}""";

    private readonly IaFalsa _ia = new();

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessarProximaAsync_MensagemDoPaciente_AgenteRespondePelaCloudApiComOTokenDaClinica()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDaMeta);
        var fila = await CriarFila(meta);
        var wamid = await fila.EnfileirarAsync("Vocês atendem sábado?", remetente: WebhookDeTeste.Remetente);

        Assert.True(await Processar(fila));

        Assert.Equal($"https://graph.facebook.com/v26.0/{WebhookDeTeste.PhoneNumberId}/messages", meta.Url?.ToString());
        Assert.Equal($"Bearer {ClinicasDeTeste.Token}", meta.Autorizacao);
        var corpo = JsonNode.Parse(meta.Corpo!)!;
        Assert.Equal(WebhookDeTeste.Remetente, corpo["to"]!.GetValue<string>());
        Assert.StartsWith(IaFalsa.Saudacao, corpo["text"]!["body"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Vocês atendem sábado?", Assert.IsType<TextoLlm>(Assert.Single(Assert.Single(_ia.Pedidos).Mensagens[^1].Conteudo)).Texto);
        Assert.Equal(StatusMensagemEntrada.Processada, (await fila.BuscarAsync(wamid)).Status);
    }

    [Fact]
    public async Task ProcessarProximaAsync_MetaRecusaOEnvio_VoltaParaAFilaSemMensagemFixa()
    {
        var meta = new MetaFalsa(HttpStatusCode.BadRequest, RecusaDaMeta);
        var fila = await CriarFila(meta);
        var wamid = await fila.EnfileirarAsync("Oi");

        await Processar(fila);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, gravada.Status);
        Assert.Contains("131030", gravada.UltimoErro);
        Assert.Single(_ia.Pedidos);
    }

    [Fact]
    public async Task ProcessarProximaAsync_IaRecusa_SaiDaFilaNaHoraEPacienteRecebeAMensagemFixa()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDaMeta);
        var fila = await CriarFila(meta);
        _ia.Responder(IaFalsa.Texto(string.Empty, MotivoParada.Recusa));
        var wamid = await fila.EnfileirarAsync("Oi", remetente: WebhookDeTeste.Remetente);

        await Processar(fila);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Falhou, gravada.Status);
        Assert.Equal(1, gravada.Tentativas);
        Assert.Contains(nameof(FalhaNaIaException), gravada.UltimoErro);
        AssertMensagemFixaComAviso(meta);

        // A equipe assume a conversa: o handoff fica aberto com a origem da falha.
        await using var escopo = fila.CriarEscopoDaClinica();
        var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        var handoff = await banco.Handoffs.AsNoTracking().SingleAsync(Cancelamento);
        Assert.Equal(OrigemHandoff.FalhaNoAtendimento, handoff.Origem);
        Assert.Equal(EstadoConversa.AguardandoHumano, (await banco.Conversas.AsNoTracking().SingleAsync(Cancelamento)).Estado);
    }

    [Fact]
    public async Task ProcessarProximaAsync_IaForaDoArAteAcabarAsTentativas_MensagemFixaSoNaUltima()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDaMeta);
        var fila = await CriarFila(meta, new() { ["Fila:MaximoDeTentativas"] = "2" });
        _ia.FalharCom = new FalhaNaIaException("A API está sobrecarregada.", transitoria: true, statusHttp: 529);
        var wamid = await fila.EnfileirarAsync("Oi");

        await Processar(fila);
        Assert.Null(meta.Corpo);
        Assert.Equal(StatusMensagemEntrada.Pendente, (await fila.BuscarAsync(wamid)).Status);

        fila.Relogio.Avancar(TimeSpan.FromMinutes(1));
        await Processar(fila);

        Assert.Equal(StatusMensagemEntrada.Falhou, (await fila.BuscarAsync(wamid)).Status);
        AssertMensagemFixaComAviso(meta);
    }

    [Fact]
    public async Task ProcessarProximaAsync_MensagemFixaTambemFalha_FicaSoNoLog()
    {
        var meta = new MetaFalsa(HttpStatusCode.BadRequest, RecusaDaMeta);
        var fila = await CriarFila(meta);
        _ia.Responder(IaFalsa.Texto(string.Empty, MotivoParada.Recusa));
        var wamid = await fila.EnfileirarAsync("Oi");

        Assert.True(await Processar(fila));

        Assert.Equal(StatusMensagemEntrada.Falhou, (await fila.BuscarAsync(wamid)).Status);
        AssertMensagemFixaComAviso(meta);
    }

    // Primeiro contato: a mensagem fixa leva o aviso de privacidade, que a IA não chegou a dar.
    private static void AssertMensagemFixaComAviso(MetaFalsa meta)
    {
        var enviada = JsonNode.Parse(meta.Corpo!)!["text"]!["body"]!.GetValue<string>();
        Assert.StartsWith(AvisarFalhaNoAtendimento.Texto, enviada, StringComparison.Ordinal);
        Assert.Contains("conforme a LGPD", enviada, StringComparison.Ordinal);
    }

    private Task<FilaDeTeste> CriarFila(MetaFalsa meta, Dictionary<string, string?>? configuracao = null) =>
        FilaDeTeste.CriarAsync(postgres, configuracaoExtra: configuracao, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<ILlmClient>(_ia);
            services.AddHttpClient<IWhatsAppGateway, WhatsAppCloudApiClient>()
                .ConfigurePrimaryHttpMessageHandler(() => meta);
        });

    private static Task<bool> Processar(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<ProcessadorDaFila>().ProcessarProximaAsync(Cancelamento);
}
