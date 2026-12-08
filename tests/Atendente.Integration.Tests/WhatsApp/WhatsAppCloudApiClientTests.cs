using System.Net;
using System.Text.Json.Nodes;
using Atendente.Application.WhatsApp;
using Atendente.Infrastructure;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.WhatsApp;

// Nenhum teste chama a Meta: um HttpMessageHandler falso responde no lugar dela
// e guarda a requisição para conferirmos o que seria enviado.
public class WhatsAppCloudApiClientTests
{
    private const string AccessToken = "access-token-ficticio";
    private const string PhoneNumberId = "123456789012345";
    private const string Destinatario = "5563900000001";

    private const string RespostaDeSucesso =
        """{"messaging_product":"whatsapp","contacts":[{"input":"5563900000001","wa_id":"5563900000001"}],"messages":[{"id":"wamid.enviada-0001"}]}""";

    [Fact]
    public async Task EnviarTextoAsync_RespostaDeSucesso_DevolveOWamid()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        var wamid = await CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento);

        Assert.Equal("wamid.enviada-0001", wamid);
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_FazPostNaUrlDaVersaoEDoNumero()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento);

        Assert.Equal(HttpMethod.Post, meta.Metodo);
        Assert.Equal($"https://graph.facebook.com/v26.0/{PhoneNumberId}/messages", meta.Url?.ToString());
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_MandaOTokenDoNumeroComoBearer()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento);

        Assert.Equal($"Bearer {AccessToken}", meta.Autorizacao);
    }

    [Fact]
    public async Task EnviarTextoAsync_DoisNumeros_CadaEnvioUsaONumeroEOTokenDele()
    {
        const string outroNumero = "543210987654321";
        var credenciais = new CredenciaisFalsas { [outroNumero] = "token-da-outra-clinica" };
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta, credenciais).EnviarTextoAsync(outroNumero, Destinatario, "Olá!", Cancelamento);

        Assert.Equal($"https://graph.facebook.com/v26.0/{outroNumero}/messages", meta.Url?.ToString());
        Assert.Equal("Bearer token-da-outra-clinica", meta.Autorizacao);
    }

    [Fact]
    public async Task EnviarTextoAsync_NumeroSemCredencial_LancaFalhaNoEnvioSemChamarAMeta()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync("999999999999999", Destinatario, "Olá!", Cancelamento));
        Assert.Null(meta.Url);
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_MandaCorpoNoFormatoDaCloudApi()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Sua consulta está confirmada", Cancelamento);

        var corpo = JsonNode.Parse(meta.Corpo!)!;
        Assert.Equal("whatsapp", corpo["messaging_product"]!.GetValue<string>());
        Assert.Equal("individual", corpo["recipient_type"]!.GetValue<string>());
        Assert.Equal(Destinatario, corpo["to"]!.GetValue<string>());
        Assert.Equal("text", corpo["type"]!.GetValue<string>());
        Assert.Equal("Sua consulta está confirmada", corpo["text"]!["body"]!.GetValue<string>());
        Assert.False(corpo["text"]!["preview_url"]!.GetValue<bool>());
    }

    [Fact]
    public async Task EnviarTextoAsync_MetaDevolveErro_LancaFalhaNoEnvioComOCodigo()
    {
        var meta = new MetaFalsa(
            HttpStatusCode.BadRequest,
            """{"error":{"message":"Recipient phone number not in allowed list","type":"OAuthException","code":131030,"fbtrace_id":"Aficticio"}}""");

        var falha = await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento));

        Assert.Equal(131030, falha.CodigoErro);
        Assert.Contains("400", falha.Message);
    }

    [Fact]
    public async Task EnviarTextoAsync_ErroSemJson_LancaFalhaNoEnvioSemCodigo()
    {
        var meta = new MetaFalsa(HttpStatusCode.BadGateway, "<html>502 Bad Gateway</html>");

        var falha = await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento));

        Assert.Null(falha.CodigoErro);
        Assert.Contains("502", falha.Message);
    }

    [Fact]
    public async Task EnviarTextoAsync_SucessoSemIdDaMensagem_LancaFalhaNoEnvio()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, """{"messaging_product":"whatsapp","messages":[]}""");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento));
    }

    [Fact]
    public async Task EnviarTextoAsync_FalhaDeRede_LancaFalhaNoEnvio()
    {
        var meta = new MetaFalsa(new HttpRequestException("Conexão recusada"));

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, "Olá!", Cancelamento));
    }

    [Fact]
    public async Task EnviarTextoAsync_TextoAcimaDoLimite_LancaSemChamarAMeta()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);
        var texto = new string('a', IWhatsAppGateway.TamanhoMaximoTexto + 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => CriarGateway(meta).EnviarTextoAsync(PhoneNumberId, Destinatario, texto, Cancelamento));
        Assert.Null(meta.Url);
    }

    [Theory]
    [InlineData("", Destinatario, "Olá!")]
    [InlineData(PhoneNumberId, "", "Olá!")]
    [InlineData(PhoneNumberId, Destinatario, "")]
    [InlineData(PhoneNumberId, Destinatario, "   ")]
    public async Task EnviarTextoAsync_NumeroDestinatarioOuTextoVazio_LancaSemChamarAMeta(
        string phoneNumberId, string destinatario, string texto)
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => CriarGateway(meta).EnviarTextoAsync(phoneNumberId, destinatario, texto, Cancelamento));
        Assert.Null(meta.Url);
    }

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static IWhatsAppGateway CriarGateway(MetaFalsa meta, CredenciaisFalsas? credenciais = null)
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WhatsApp:VerifyToken"] = "verify-token-ficticio",
                ["WhatsApp:AppSecret"] = "app-secret-ficticio",
                ["WhatsApp:GraphApiVersion"] = "v26.0",
            })
            .Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(configuracao, "Host=localhost;Database=atendente_testes;Username=teste;Password=teste");

        // As credenciais vêm de um dicionário, não do banco: aqui o assunto é só o HTTP.
        services.AddSingleton<ICredenciaisWhatsApp>(credenciais ?? new CredenciaisFalsas { [PhoneNumberId] = AccessToken });

        // Troca só o "fio" do HttpClient: endereço e timeout continuam vindo do AddInfrastructure.
        services.AddHttpClient<IWhatsAppGateway, Infrastructure.WhatsApp.CloudApi.WhatsAppCloudApiClient>()
            .ConfigurePrimaryHttpMessageHandler(() => meta);

        return services.BuildServiceProvider().GetRequiredService<IWhatsAppGateway>();
    }

    private sealed class CredenciaisFalsas : Dictionary<string, string>, ICredenciaisWhatsApp
    {
        public Task<CredencialDeEnvio> ObterAsync(string phoneNumberId, CancellationToken cancellationToken) =>
            TryGetValue(phoneNumberId, out var token)
                ? Task.FromResult(new CredencialDeEnvio(phoneNumberId, token))
                : throw new FalhaNoEnvioException($"O número {phoneNumberId} não está cadastrado para a clínica.");
    }
}
