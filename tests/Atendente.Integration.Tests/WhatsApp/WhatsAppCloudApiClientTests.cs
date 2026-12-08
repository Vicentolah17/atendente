using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Atendente.Application.WhatsApp;
using Atendente.Infrastructure;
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

        var wamid = await CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken);

        Assert.Equal("wamid.enviada-0001", wamid);
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_FazPostNaUrlDaVersaoEDoNumero()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, meta.Metodo);
        Assert.Equal($"https://graph.facebook.com/v26.0/{PhoneNumberId}/messages", meta.Url?.ToString());
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_MandaOTokenComoBearer()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken);

        Assert.Equal($"Bearer {AccessToken}", meta.Autorizacao);
    }

    [Fact]
    public async Task EnviarTextoAsync_QualquerTexto_MandaCorpoNoFormatoDaCloudApi()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await CriarGateway(meta).EnviarTextoAsync(Destinatario, "Sua consulta está confirmada", TestContext.Current.CancellationToken);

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
            () => CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken));

        Assert.Equal(131030, falha.CodigoErro);
        Assert.Contains("400", falha.Message);
    }

    [Fact]
    public async Task EnviarTextoAsync_ErroSemJson_LancaFalhaNoEnvioSemCodigo()
    {
        var meta = new MetaFalsa(HttpStatusCode.BadGateway, "<html>502 Bad Gateway</html>");

        var falha = await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken));

        Assert.Null(falha.CodigoErro);
        Assert.Contains("502", falha.Message);
    }

    [Fact]
    public async Task EnviarTextoAsync_SucessoSemIdDaMensagem_LancaFalhaNoEnvio()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, """{"messaging_product":"whatsapp","messages":[]}""");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EnviarTextoAsync_FalhaDeRede_LancaFalhaNoEnvio()
    {
        var meta = new MetaFalsa(new HttpRequestException("Conexão recusada"));

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CriarGateway(meta).EnviarTextoAsync(Destinatario, "Olá!", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EnviarTextoAsync_TextoAcimaDoLimite_LancaSemChamarAMeta()
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);
        var texto = new string('a', IWhatsAppGateway.TamanhoMaximoTexto + 1);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => CriarGateway(meta).EnviarTextoAsync(Destinatario, texto, TestContext.Current.CancellationToken));
        Assert.Null(meta.Url);
    }

    [Theory]
    [InlineData("", "Olá!")]
    [InlineData(Destinatario, "")]
    [InlineData(Destinatario, "   ")]
    public async Task EnviarTextoAsync_DestinatarioOuTextoVazio_LancaSemChamarAMeta(string destinatario, string texto)
    {
        var meta = new MetaFalsa(HttpStatusCode.OK, RespostaDeSucesso);

        await Assert.ThrowsAnyAsync<ArgumentException>(
            () => CriarGateway(meta).EnviarTextoAsync(destinatario, texto, TestContext.Current.CancellationToken));
        Assert.Null(meta.Url);
    }

    private static IWhatsAppGateway CriarGateway(MetaFalsa meta)
    {
        var configuracao = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WhatsApp:VerifyToken"] = "verify-token-ficticio",
                ["WhatsApp:AppSecret"] = "app-secret-ficticio",
                ["WhatsApp:AccessToken"] = AccessToken,
                ["WhatsApp:PhoneNumberId"] = PhoneNumberId,
                ["WhatsApp:GraphApiVersion"] = "v26.0",
            })
            .Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(configuracao, "Host=localhost;Database=atendente_testes;Username=teste;Password=teste");

        // Troca só o "fio" do HttpClient: endereço, token e timeout continuam vindo do AddInfrastructure.
        services.AddHttpClient<IWhatsAppGateway, Infrastructure.WhatsApp.CloudApi.WhatsAppCloudApiClient>()
            .ConfigurePrimaryHttpMessageHandler(() => meta);

        return services.BuildServiceProvider().GetRequiredService<IWhatsAppGateway>();
    }

    private sealed class MetaFalsa : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _resposta = string.Empty;
        private readonly Exception? _excecao;

        public MetaFalsa(HttpStatusCode status, string resposta)
        {
            _status = status;
            _resposta = resposta;
        }

        public MetaFalsa(Exception excecao) => _excecao = excecao;

        public HttpMethod? Metodo { get; private set; }

        public Uri? Url { get; private set; }

        public string? Autorizacao { get; private set; }

        public string? Corpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Metodo = request.Method;
            Url = request.RequestUri;
            Autorizacao = request.Headers.Authorization?.ToString();
            Corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);

            if (_excecao is not null)
            {
                throw _excecao;
            }

            return new HttpResponseMessage(_status)
            {
                Content = new StringContent(_resposta, Encoding.UTF8, "application/json"),
            };
        }
    }
}
