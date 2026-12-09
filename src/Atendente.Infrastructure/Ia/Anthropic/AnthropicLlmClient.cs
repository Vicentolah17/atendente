using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using Atendente.Application.Ia;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Ia.Anthropic;

/// <summary>
/// <see cref="ILlmClient"/> sobre a Messages API da Anthropic, usando o SDK oficial para C#.
/// Traduz os tipos da Application para os do SDK e de volta, e as exceções do SDK para
/// <see cref="FalhaNaIaException"/>.
/// </summary>
/// <remarks>
/// O HttpClient vem do IHttpClientFactory e é entregue ao SDK, que cuida do endereço, dos cabeçalhos
/// de autenticação e versão, do timeout e das novas tentativas.
/// Nada do conteúdo da conversa vai para o log: o paciente pode citar dados de saúde (LGPD).
/// </remarks>
public sealed class AnthropicLlmClient : ILlmClient
{
    private readonly AnthropicClient _cliente;
    private readonly LlmOptions _opcoes;
    private readonly ILogger<AnthropicLlmClient> _logger;

    public AnthropicLlmClient(HttpClient http, IOptions<LlmOptions> opcoes, ILogger<AnthropicLlmClient> logger)
    {
        _opcoes = opcoes.Value;
        _logger = logger;
        _cliente = new AnthropicClient
        {
            HttpClient = http,
            ApiKey = _opcoes.ApiKey,
            BaseUrl = _opcoes.EnderecoBase,
            Timeout = TimeSpan.FromSeconds(_opcoes.TimeoutSegundos),
            MaxRetries = _opcoes.Retentativas,
        };
    }

    public async Task<RespostaLlm> GerarAsync(PedidoLlm pedido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentException.ThrowIfNullOrWhiteSpace(pedido.Sistema, nameof(pedido.Sistema));
        if (pedido.Mensagens.Count == 0)
        {
            throw new ArgumentException("O pedido precisa de pelo menos uma mensagem.", nameof(pedido));
        }

        var parametros = MontarParametros(pedido);

        Message mensagem;
        try
        {
            mensagem = await _cliente.Messages.Create(parametros, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception erro) when (Traduzir(erro, parametros.Model.Raw()) is { } falha)
        {
            throw falha;
        }

        var resposta = Converter(mensagem);

        _logger.LogInformation(
            "IA respondeu: modelo {Modelo}, parada {MotivoParada}, tokens de entrada {TokensEntrada} (cache lido {CacheLeitura}, gravado {CacheEscrita}), de saída {TokensSaida}, id {MensagemIaId}",
            resposta.Modelo,
            resposta.MotivoParada,
            resposta.Uso.Entrada,
            resposta.Uso.CacheLeitura,
            resposta.Uso.CacheEscrita,
            resposta.Uso.Saida,
            resposta.Id);

        return resposta;
    }

    private MessageCreateParams MontarParametros(PedidoLlm pedido)
    {
        var parametros = new MessageCreateParams
        {
            Model = string.IsNullOrWhiteSpace(pedido.Modelo) ? _opcoes.Modelo : pedido.Modelo,
            MaxTokens = pedido.MaxTokens ?? _opcoes.MaxTokens,
            System = pedido.Sistema,
            Messages = [.. pedido.Mensagens.Select(ConverterMensagem)],
        };

        if (pedido.Ferramentas.Count > 0)
        {
            parametros = parametros with { Tools = [.. pedido.Ferramentas.Select(ConverterFerramenta)] };
        }

        if (_opcoes.Esforco is { } esforco)
        {
            parametros = parametros with { OutputConfig = new OutputConfig { Effort = ConverterEsforco(esforco) } };
        }

        return parametros;
    }

    private static MessageParam ConverterMensagem(MensagemLlm mensagem)
    {
        List<ContentBlockParam> blocos = [.. mensagem.Conteudo.Select(bloco => ConverterBloco(bloco, mensagem.Papel))];

        return mensagem.Papel switch
        {
            PapelLlm.Usuario => new UserMessageParam { Content = blocos },
            PapelLlm.Assistente => new AssistantMessageParam { Content = blocos },
            _ => throw new ArgumentOutOfRangeException(nameof(mensagem), mensagem.Papel, "Papel desconhecido."),
        };
    }

    private static ContentBlockParam ConverterBloco(BlocoLlm bloco, PapelLlm papel) => (bloco, papel) switch
    {
        (TextoLlm texto, _) => new TextBlockParam { Text = texto.Texto },
        (ResultadoDeFerramentaLlm resultado, PapelLlm.Usuario) => new ToolResultBlockParam
        {
            ToolUseID = resultado.UsoId,
            Content = resultado.Conteudo,
            IsError = resultado.Erro,
        },
        (UsoDeFerramentaLlm uso, PapelLlm.Assistente) => new ToolUseBlockParam
        {
            ID = uso.Id,
            Name = uso.Nome,
            Input = ParaDicionario(uso.Entrada, $"a entrada da ferramenta {uso.Nome}"),
        },
        (PensamentoLlm pensamento, PapelLlm.Assistente) => new ThinkingBlockParam
        {
            Thinking = pensamento.Texto,
            Signature = pensamento.Assinatura,
        },
        (PensamentoOcultoLlm oculto, PapelLlm.Assistente) => new RedactedThinkingBlockParam { Data = oculto.Dados },
        _ => throw new ArgumentException($"{bloco.GetType().Name} não pode aparecer numa mensagem de {papel}."),
    };

    private static ToolUnion ConverterFerramenta(FerramentaLlm ferramenta)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ferramenta.Nome, nameof(ferramenta.Nome));
        ArgumentException.ThrowIfNullOrWhiteSpace(ferramenta.Descricao, nameof(ferramenta.Descricao));

        var esquema = ParaDicionario(ferramenta.EsquemaDeEntrada, $"o esquema da ferramenta {ferramenta.Nome}");

        // O SDK monta o "type": "object" sozinho; aqui só passam as propriedades e as obrigatórias.
        // Qualquer outra chave seria perdida em silêncio, então é recusada.
        var desconhecidas = esquema.Keys.Except(["type", "properties", "required"]).ToList();
        if (desconhecidas.Count > 0 || (esquema.TryGetValue("type", out var tipo) && tipo.GetString() != "object"))
        {
            throw new ArgumentException(
                $"O esquema da ferramenta {ferramenta.Nome} deve ser um objeto só com type, properties e required.");
        }

        return new Tool
        {
            Name = ferramenta.Nome,
            Description = ferramenta.Descricao,
            InputSchema = new()
            {
                Properties = esquema.TryGetValue("properties", out var propriedades)
                    ? ParaDicionario(propriedades, $"as propriedades da ferramenta {ferramenta.Nome}")
                    : new Dictionary<string, JsonElement>(),
                Required = esquema.TryGetValue("required", out var obrigatorias)
                    ? [.. obrigatorias.EnumerateArray().Select(o => o.GetString()!)]
                    : [],
            },
        };
    }

    private static Effort ConverterEsforco(string esforco) => esforco switch
    {
        "low" => Effort.Low,
        "medium" => Effort.Medium,
        "high" => Effort.High,
        "xhigh" => Effort.Xhigh,
        "max" => Effort.Max,
        _ => throw new ArgumentOutOfRangeException(nameof(esforco), esforco, "Esforço desconhecido."),
    };

    private static RespostaLlm Converter(Message mensagem)
    {
        List<BlocoLlm> conteudo = [];
        foreach (var bloco in mensagem.Content)
        {
            if (bloco.TryPickText(out var texto))
            {
                conteudo.Add(new TextoLlm(texto.Text));
            }
            else if (bloco.TryPickToolUse(out var pedidoDeFerramenta))
            {
                conteudo.Add(new UsoDeFerramentaLlm(pedidoDeFerramenta.ID, pedidoDeFerramenta.Name, JsonSerializer.SerializeToElement(pedidoDeFerramenta.Input)));
            }
            else if (bloco.TryPickThinking(out var pensamento))
            {
                conteudo.Add(new PensamentoLlm(pensamento.Thinking, pensamento.Signature));
            }
            else if (bloco.TryPickRedactedThinking(out var oculto))
            {
                conteudo.Add(new PensamentoOcultoLlm(oculto.Data));
            }

            // Outros tipos de bloco só aparecem com ferramentas do próprio provedor, que não usamos.
        }

        var tokens = mensagem.Usage;

        return new RespostaLlm(
            mensagem.ID,
            mensagem.Model.Raw(),
            conteudo,
            ConverterMotivo(mensagem.StopReason?.Raw()),
            new UsoDeTokens(
                tokens.InputTokens,
                tokens.OutputTokens,
                tokens.CacheReadInputTokens ?? 0,
                tokens.CacheCreationInputTokens ?? 0));
    }

    private static MotivoParada ConverterMotivo(string? motivo) => motivo switch
    {
        "end_turn" => MotivoParada.Fim,
        "tool_use" => MotivoParada.UsoDeFerramenta,
        "max_tokens" => MotivoParada.LimiteDeTokens,
        "stop_sequence" => MotivoParada.SequenciaDeParada,
        "pause_turn" => MotivoParada.Pausa,
        "refusal" => MotivoParada.Recusa,
        _ => MotivoParada.Outro,
    };

    /// <summary>
    /// Passa as exceções do SDK para <see cref="FalhaNaIaException"/>. O SDK já tentou de novo
    /// os erros passageiros; quando chegam aqui, as tentativas dele acabaram.
    /// </summary>
    private FalhaNaIaException? Traduzir(Exception erro, string modelo)
    {
        var falha = erro switch
        {
            AnthropicApiException api => new FalhaNaIaException(
                $"A API da Anthropic respondeu {(int)api.StatusCode}.",
                transitoria: (int)api.StatusCode is 408 or 409 or 429 or >= 500,
                statusHttp: (int)api.StatusCode,
                innerException: erro),
            AnthropicIOException => new FalhaNaIaException(
                "Não foi possível falar com a API da Anthropic.", transitoria: true, innerException: erro),

            // Timeout do SDK: o cancelamento não veio de quem chamou (esse caso é relançado antes).
            OperationCanceledException => new FalhaNaIaException(
                $"A API da Anthropic não respondeu em {_opcoes.TimeoutSegundos} segundos.", transitoria: true, innerException: erro),
            _ => null,
        };

        if (falha is not null)
        {
            _logger.LogWarning(
                erro,
                "Falha ao chamar a IA: modelo {Modelo}, status {StatusHttp}, transitória {Transitoria}",
                modelo,
                falha.StatusHttp,
                falha.Transitoria);
        }

        return falha;
    }

    private static Dictionary<string, JsonElement> ParaDicionario(JsonElement json, string descricao)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            throw new ArgumentException($"Esperava um objeto JSON em {descricao}.");
        }

        return json.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
    }
}
