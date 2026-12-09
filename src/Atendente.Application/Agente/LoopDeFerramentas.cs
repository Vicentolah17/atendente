using System.Diagnostics;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Ia;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Agente;

/// <summary>
/// Conversa com a IA até a resposta final: a cada pedido de ferramenta, executa, devolve o
/// resultado e chama de novo, com um limite de rodadas.
/// </summary>
/// <remarks>
/// A resposta do assistente volta inteira para a IA a cada rodada, com os blocos de raciocínio,
/// como a API exige. Os pedidos de ferramenta de uma rodada são executados em sequência, porque
/// o DbContext não aceita uso em paralelo, e os resultados voltam juntos numa só mensagem.
/// </remarks>
public sealed class LoopDeFerramentas
{
    /// <summary>Chamadas à IA por atendimento. Um atendimento normal usa duas ou três.</summary>
    public const int MaximoDeRodadas = 6;

    private readonly ILlmClient _llm;
    private readonly ILogger<LoopDeFerramentas> _logger;
    private readonly Dictionary<string, IFerramentaDoAgente> _ferramentas;
    private readonly IReadOnlyList<FerramentaLlm> _definicoes;

    public LoopDeFerramentas(ILlmClient llm, IEnumerable<IFerramentaDoAgente> ferramentas, ILogger<LoopDeFerramentas> logger)
    {
        _llm = llm;
        _logger = logger;

        var lista = ferramentas.ToList();
        var repetida = lista.GroupBy(f => f.Definicao.Nome).FirstOrDefault(g => g.Count() > 1);
        if (repetida is not null)
        {
            throw new InvalidOperationException($"Duas ferramentas com o mesmo nome: {repetida.Key}.");
        }

        _ferramentas = lista.ToDictionary(f => f.Definicao.Nome);
        _definicoes = [.. lista.Select(f => f.Definicao)];
    }

    /// <summary>As ferramentas oferecidas à IA em toda chamada.</summary>
    public IReadOnlyList<FerramentaLlm> Ferramentas => _definicoes;

    /// <summary>
    /// Leva o pedido até a resposta final. As ferramentas do pedido são trocadas pelas registradas,
    /// para a IA nunca ver uma ferramenta que o loop não sabe executar.
    /// </summary>
    /// <exception cref="FalhaNaIaException">A IA falhou ou passou do limite de rodadas.</exception>
    public async Task<RespostaDoAgente> ExecutarAsync(
        PedidoLlm pedido, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(contexto);

        List<MensagemLlm> mensagens = [.. pedido.Mensagens];
        var uso = UsoDeTokens.Zero;

        for (var rodada = 1; ; rodada++)
        {
            // Uma cópia por chamada: a lista continua crescendo depois.
            var resposta = await _llm.GerarAsync(pedido with { Mensagens = [.. mensagens], Ferramentas = _definicoes }, cancellationToken);
            uso += resposta.Uso;

            var pedidosDeFerramenta = resposta.UsosDeFerramenta;
            if (resposta.MotivoParada != MotivoParada.UsoDeFerramenta || pedidosDeFerramenta.Count == 0)
            {
                return new RespostaDoAgente(resposta.Texto, resposta.MotivoParada, uso, rodada, resposta.Modelo);
            }

            // Sem rodada para mandar o resultado: nem executa, para não alterar dados à toa.
            if (rodada == MaximoDeRodadas)
            {
                throw new FalhaNaIaException(
                    $"A IA pediu ferramentas por {MaximoDeRodadas} rodadas sem chegar a uma resposta.", transitoria: false);
            }

            mensagens.Add(MensagemLlm.DoAssistente(resposta.Conteudo));

            List<BlocoLlm> resultados = [];
            foreach (var pedidoDeFerramenta in pedidosDeFerramenta)
            {
                resultados.Add(await ExecutarAsync(pedidoDeFerramenta, contexto, rodada, cancellationToken));
            }

            mensagens.Add(MensagemLlm.DoUsuario(resultados));
        }
    }

    private async Task<ResultadoDeFerramentaLlm> ExecutarAsync(
        UsoDeFerramentaLlm pedido, ContextoDasFerramentas contexto, int rodada, CancellationToken cancellationToken)
    {
        if (!_ferramentas.TryGetValue(pedido.Nome, out var ferramenta))
        {
            _logger.LogWarning("A IA pediu uma ferramenta que não existe: {Ferramenta} (rodada {Rodada})", pedido.Nome, rodada);
            return new ResultadoDeFerramentaLlm(pedido.Id, $"A ferramenta {pedido.Nome} não existe.", Erro: true);
        }

        var cronometro = Stopwatch.StartNew();
        try
        {
            var resultado = await ferramenta.ExecutarAsync(pedido.Entrada, contexto, cancellationToken);

            // Só o nome e o tempo: a entrada e o resultado podem ter dados do paciente (LGPD).
            _logger.LogInformation(
                "Ferramenta {Ferramenta} executada em {DuracaoMs} ms (rodada {Rodada})", pedido.Nome, cronometro.ElapsedMilliseconds, rodada);
            return new ResultadoDeFerramentaLlm(pedido.Id, resultado);
        }
        catch (EntradaInvalidaException erro)
        {
            _logger.LogWarning("Ferramenta {Ferramenta} recebeu entrada inválida (rodada {Rodada})", pedido.Nome, rodada);
            return new ResultadoDeFerramentaLlm(pedido.Id, erro.Message, Erro: true);
        }
    }
}
