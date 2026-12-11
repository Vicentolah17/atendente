using System.Net;
using System.Text;
using System.Text.Json;
using Atendente.Infrastructure.Operacao;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Operacao;

// O pedido que sai para a Bot API do Telegram, com um HttpMessageHandler falso no lugar da rede.
public class CanalDeAlertasPeloTelegramTests
{
    private const string Token = "123456:TOKEN-FICTICIO";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnviarAsync_TextoCurto_PostaNoSendMessageDoBotComChatETexto()
    {
        var handler = new TelegramFalso("""{"ok":true,"result":{}}""");

        await Canal(handler).EnviarAsync("Atendente: fila travada", Cancelamento);

        var pedido = Assert.Single(handler.Pedidos);
        Assert.Equal(HttpMethod.Post, pedido.Metodo);
        Assert.Equal($"https://api.telegram.org/bot{Token}/sendMessage", pedido.Url);
        using var corpo = JsonDocument.Parse(pedido.Corpo);
        Assert.Equal("987654321", corpo.RootElement.GetProperty("chat_id").GetString());
        Assert.Equal("Atendente: fila travada", corpo.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task EnviarAsync_TextoAcimaDoLimite_CortaEm4096Caracteres()
    {
        var handler = new TelegramFalso("""{"ok":true,"result":{}}""");

        await Canal(handler).EnviarAsync(new string('a', 5_000), Cancelamento);

        using var corpo = JsonDocument.Parse(Assert.Single(handler.Pedidos).Corpo);
        var texto = corpo.RootElement.GetProperty("text").GetString()!;
        Assert.Equal(CanalDeAlertasPeloTelegram.TamanhoMaximoDoTexto, texto.Length);
        Assert.EndsWith("…", texto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnviarAsync_TelegramRecusa_LancaComADescricaoESemOToken()
    {
        var handler = new TelegramFalso("""{"ok":false,"error_code":400,"description":"Bad Request: chat not found"}""", HttpStatusCode.BadRequest);

        var erro = await Assert.ThrowsAsync<HttpRequestException>(() => Canal(handler).EnviarAsync("teste", Cancelamento));

        Assert.Contains("chat not found", erro.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, erro.Message, StringComparison.Ordinal);
    }

    private static CanalDeAlertasPeloTelegram Canal(TelegramFalso handler) =>
        new(
            new HttpClient(handler) { BaseAddress = new Uri("https://api.telegram.org/") },
            Options.Create(new AlertasOptions { TelegramTokenDoBot = Token, TelegramChatId = "987654321" }));

    private sealed class TelegramFalso(string resposta, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(HttpMethod Metodo, string Url, string Corpo)> Pedidos { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var corpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Pedidos.Add((request.Method, request.RequestUri!.ToString(), corpo));
            return new HttpResponseMessage(status) { Content = new StringContent(resposta, Encoding.UTF8, "application/json") };
        }
    }
}
