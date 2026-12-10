using System.Collections.Concurrent;
using System.Text.Json;
using Atendente.Application.Ia;

namespace Atendente.Integration.Tests.Agente;

/// <summary>
/// Faz o papel da IA: devolve as respostas na ordem (a última se repete) e guarda os pedidos.
/// Sem respostas configuradas, cumprimenta o paciente.
/// </summary>
internal sealed class IaFalsa : ILlmClient
{
    public const string Modelo = "claude-haiku-5-5";

    public const string Saudacao = "Olá! Sou a assistente virtual da clínica. Como posso ajudar?";

    private readonly ConcurrentQueue<RespostaLlm> _respostas = new();

    private RespostaLlm _ultima = Texto(Saudacao);

    public ConcurrentQueue<PedidoLlm> Pedidos { get; } = new();

    public Exception? FalharCom { get; set; }

    public static RespostaLlm Texto(string texto, MotivoParada parada = MotivoParada.Fim, UsoDeTokens? uso = null) =>
        new($"msg_{Guid.NewGuid():N}", Modelo, [new TextoLlm(texto)], parada, uso ?? new UsoDeTokens(1_200, 80));

    public static RespostaLlm Ferramenta(string nome, object entrada) =>
        new(
            $"msg_{Guid.NewGuid():N}",
            Modelo,
            [new UsoDeFerramentaLlm($"toolu_{Guid.NewGuid():N}", nome, JsonSerializer.SerializeToElement(entrada))],
            MotivoParada.UsoDeFerramenta,
            new UsoDeTokens(1_000, 40));

    public IaFalsa Responder(params RespostaLlm[] respostas)
    {
        foreach (var resposta in respostas)
        {
            _respostas.Enqueue(resposta);
        }

        return this;
    }

    public Task<RespostaLlm> GerarAsync(PedidoLlm pedido, CancellationToken cancellationToken)
    {
        Pedidos.Enqueue(pedido);
        if (FalharCom is not null)
        {
            throw FalharCom;
        }

        if (_respostas.TryDequeue(out var resposta))
        {
            _ultima = resposta;
        }

        return Task.FromResult(_ultima);
    }
}
