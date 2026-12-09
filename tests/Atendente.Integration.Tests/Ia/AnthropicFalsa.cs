using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Atendente.Integration.Tests.Ia;

/// <summary>
/// Faz o papel da API da Anthropic nos testes: devolve as respostas na ordem em que foram dadas
/// (a última se repete) e guarda cada requisição recebida.
/// </summary>
internal sealed class AnthropicFalsa : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Corpo)> _respostas = new();
    private (HttpStatusCode Status, string Corpo) _ultima;

    public AnthropicFalsa(params (HttpStatusCode Status, string Corpo)[] respostas)
    {
        foreach (var resposta in respostas)
        {
            _respostas.Enqueue(resposta);
        }

        _ultima = respostas[^1];
    }

    /// <summary>Se preenchida, cada requisição falha com ela, como numa queda de rede.</summary>
    public Exception? Excecao { get; init; }

    public List<RequisicaoRecebida> Requisicoes { get; } = [];

    public RequisicaoRecebida Ultima => Requisicoes[^1];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var corpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requisicoes.Add(new RequisicaoRecebida(
            request.Method,
            request.RequestUri,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("anthropic-version", out var versao) ? versao.Single() : null,
            corpo is null ? null : JsonNode.Parse(corpo)));

        if (Excecao is not null)
        {
            throw Excecao;
        }

        if (_respostas.TryDequeue(out var proxima))
        {
            _ultima = proxima;
        }

        return new HttpResponseMessage(_ultima.Status)
        {
            Content = new StringContent(_ultima.Corpo, Encoding.UTF8, "application/json"),
        };
    }
}

internal sealed record RequisicaoRecebida(HttpMethod Metodo, Uri? Url, string? Autorizacao, string? VersaoDaApi, JsonNode? Corpo);

/// <summary>Respostas no formato documentado da Messages API.</summary>
internal static class RespostasDaAnthropic
{
    public static string Texto(string texto, string stopReason = "end_turn") => $$"""
        {
          "id": "msg_ficticia_0001",
          "type": "message",
          "role": "assistant",
          "model": "claude-haiku-5-5",
          "content": [{ "type": "text", "text": "{{texto}}" }],
          "stop_reason": "{{stopReason}}",
          "stop_sequence": null,
          "usage": {
            "input_tokens": 1200,
            "output_tokens": 85,
            "cache_creation_input_tokens": 300,
            "cache_read_input_tokens": 2000
          }
        }
        """;

    public const string PedidoDeFerramenta = """
        {
          "id": "msg_ficticia_0002",
          "type": "message",
          "role": "assistant",
          "model": "claude-haiku-5-5",
          "content": [
            { "type": "thinking", "thinking": "", "signature": "assinatura-ficticia" },
            { "type": "text", "text": "Vou conferir os valores." },
            { "type": "tool_use", "id": "toolu_ficticio_01", "name": "buscar_procedimentos", "input": { "termo": "limpeza de pele" } }
          ],
          "stop_reason": "tool_use",
          "stop_sequence": null,
          "usage": { "input_tokens": 900, "output_tokens": 60 }
        }
        """;

    public static string Erro(string tipo) => $$"""
        { "type": "error", "error": { "type": "{{tipo}}", "message": "mensagem fictícia" }, "request_id": "req_ficticia_0001" }
        """;
}
