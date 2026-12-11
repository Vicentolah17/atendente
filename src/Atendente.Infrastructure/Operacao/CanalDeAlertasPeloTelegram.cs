using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Operacao;

/// <summary>
/// Manda o alerta pelo bot do Telegram (método sendMessage da Bot API) para a conversa do operador.
/// </summary>
/// <remarks>
/// O token vai no caminho da URL (https://api.telegram.org/bot{token}/sendMessage). Por isso o
/// HttpClient deste canal não tem os logs de requisição do .NET: eles gravariam a URL com o token.
/// </remarks>
public sealed class CanalDeAlertasPeloTelegram(HttpClient http, IOptions<AlertasOptions> opcoes) : ICanalDeAlertas
{
    /// <summary>O Telegram aceita até 4096 caracteres por mensagem.</summary>
    public const int TamanhoMaximoDoTexto = 4096;

    public async Task EnviarAsync(string texto, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(texto);
        var configuracao = opcoes.Value;
        var limitado = texto.Length > TamanhoMaximoDoTexto ? texto[..(TamanhoMaximoDoTexto - 1)] + "…" : texto;

        // "./" na frente: o token tem dois-pontos (123456:ABC...) e, sem isso, "bot123456:..." seria
        // lido como uma URL absoluta, com "bot123456" no papel de esquema.
        using var resposta = await http.PostAsJsonAsync(
            new Uri($"./bot{configuracao.TelegramTokenDoBot}/sendMessage", UriKind.Relative),
            new PedidoDeMensagem(configuracao.TelegramChatId!, limitado),
            cancellationToken);

        var corpo = await resposta.Content.ReadFromJsonAsync<RespostaDoTelegram>(cancellationToken);
        if (!resposta.IsSuccessStatusCode || corpo is not { Ok: true })
        {
            // Só o código e a descrição do Telegram: a exceção nunca leva a URL, que tem o token.
            throw new HttpRequestException(
                $"O Telegram recusou o alerta ({(int)resposta.StatusCode}): {corpo?.Description ?? "sem descrição"}",
                inner: null,
                resposta.StatusCode);
        }
    }

    private sealed record PedidoDeMensagem(
        [property: JsonPropertyName("chat_id")] string ChatId,
        [property: JsonPropertyName("text")] string Text);

    private sealed record RespostaDoTelegram(
        [property: JsonPropertyName("ok")] bool Ok,
        [property: JsonPropertyName("description")] string? Description);
}
