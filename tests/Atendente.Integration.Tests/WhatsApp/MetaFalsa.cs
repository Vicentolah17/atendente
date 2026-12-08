using System.Net;
using System.Text;

namespace Atendente.Integration.Tests.WhatsApp;

/// <summary>
/// Faz o papel da Cloud API nos testes: responde o que mandarmos e guarda a última requisição.
/// </summary>
internal sealed class MetaFalsa : HttpMessageHandler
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
