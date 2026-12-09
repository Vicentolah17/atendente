using System.Net;
using System.Text.Json;
using Atendente.Application.Ia;
using Atendente.Infrastructure;
using Atendente.Infrastructure.Ia.Anthropic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Ia;

// Nenhum teste chama a Anthropic: um HttpMessageHandler falso responde no lugar dela.
// O SDK oficial roda de verdade, então o corpo conferido aqui é o que iria para a API.
public class AnthropicLlmClientTests
{
    private const string Sistema = "Você é a atendente de uma clínica fictícia.";

    private static readonly JsonElement EsquemaDaBusca = JsonSerializer.SerializeToElement(new
    {
        type = "object",
        properties = new { termo = new { type = "string", description = "Parte do nome do procedimento." } },
        required = new[] { "termo" },
    });

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GerarAsync_PedidoSimples_FazPostNaMessagesApiComChaveEVersaoDaApi()
    {
        var anthropic = RespondeTexto("Olá!");

        await CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal(HttpMethod.Post, anthropic.Ultima.Metodo);
        Assert.Equal("https://api.anthropic.com/v1/messages", anthropic.Ultima.Url?.ToString());

        // Desde a versão 2026-10-21 da API, o SDK manda a chave como Bearer, não mais em X-Api-Key.
        Assert.Equal("Bearer chave-anthropic-ficticia", anthropic.Ultima.Autorizacao);
        Assert.Equal("2026-10-21", anthropic.Ultima.VersaoDaApi);
    }

    [Fact]
    public async Task GerarAsync_SemModeloNoPedido_UsaOModeloEOLimiteDaConfiguracao()
    {
        var anthropic = RespondeTexto("Olá!");

        await CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento);

        var corpo = anthropic.Ultima.Corpo!;
        Assert.Equal("claude-haiku-5-5", corpo["model"]!.GetValue<string>());
        Assert.Equal(16_000, corpo["max_tokens"]!.GetValue<int>());
        Assert.Equal(Sistema, corpo["system"]!.GetValue<string>());
        var mensagem = Assert.Single(corpo["messages"]!.AsArray())!;
        Assert.Equal("user", mensagem["role"]!.GetValue<string>());
        Assert.Equal("Quanto custa a limpeza de pele?", mensagem["content"]![0]!["text"]!.GetValue<string>());
        Assert.Null(corpo["tools"]);
        Assert.Null(corpo["output_config"]);
    }

    [Fact]
    public async Task GerarAsync_ModeloELimiteDaClinica_SobrepoemOPadrao()
    {
        var anthropic = RespondeTexto("Olá!");

        await CriarCliente(anthropic).GerarAsync(PedidoSimples() with { Modelo = "claude-sonnet-5-5", MaxTokens = 2_000 }, Cancelamento);

        Assert.Equal("claude-sonnet-5-5", anthropic.Ultima.Corpo!["model"]!.GetValue<string>());
        Assert.Equal(2_000, anthropic.Ultima.Corpo!["max_tokens"]!.GetValue<int>());
    }

    [Fact]
    public async Task GerarAsync_ComFerramenta_MandaNomeDescricaoEEsquema()
    {
        var anthropic = RespondeTexto("Olá!");
        var pedido = PedidoSimples() with
        {
            Ferramentas = [new FerramentaLlm("buscar_procedimentos", "Busca procedimentos da clínica pelo nome.", EsquemaDaBusca)],
        };

        await CriarCliente(anthropic).GerarAsync(pedido, Cancelamento);

        var ferramenta = Assert.Single(anthropic.Ultima.Corpo!["tools"]!.AsArray())!;
        Assert.Equal("buscar_procedimentos", ferramenta["name"]!.GetValue<string>());
        Assert.Equal("Busca procedimentos da clínica pelo nome.", ferramenta["description"]!.GetValue<string>());
        var esquema = ferramenta["input_schema"]!;
        Assert.Equal("object", esquema["type"]!.GetValue<string>());
        Assert.Equal("string", esquema["properties"]!["termo"]!["type"]!.GetValue<string>());
        Assert.Equal("termo", Assert.Single(esquema["required"]!.AsArray())!.GetValue<string>());
    }

    [Fact]
    public async Task GerarAsync_EsforcoConfigurado_MandaNoOutputConfig()
    {
        var anthropic = RespondeTexto("Olá!");

        await CriarCliente(anthropic, new() { ["Llm:Esforco"] = "low" }).GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal("low", anthropic.Ultima.Corpo!["output_config"]!["effort"]!.GetValue<string>());
    }

    [Fact]
    public async Task GerarAsync_RespostaDeTexto_DevolveTextoMotivoETokens()
    {
        var resposta = await CriarCliente(RespondeTexto("A limpeza de pele custa *R$ 150,00*."))
            .GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal("msg_ficticia_0001", resposta.Id);
        Assert.Equal("claude-haiku-5-5", resposta.Modelo);
        Assert.Equal("A limpeza de pele custa *R$ 150,00*.", resposta.Texto);
        Assert.Equal(MotivoParada.Fim, resposta.MotivoParada);
        Assert.Equal(new UsoDeTokens(1200, 85, CacheLeitura: 2000, CacheEscrita: 300), resposta.Uso);
        Assert.Empty(resposta.UsosDeFerramenta);
    }

    [Fact]
    public async Task GerarAsync_PedidoDeFerramenta_DevolveOsBlocosNaOrdem()
    {
        var anthropic = new AnthropicFalsa((HttpStatusCode.OK, RespostasDaAnthropic.PedidoDeFerramenta));

        var resposta = await CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal(MotivoParada.UsoDeFerramenta, resposta.MotivoParada);
        Assert.Collection(
            resposta.Conteudo,
            pensamento => Assert.Equal("assinatura-ficticia", Assert.IsType<PensamentoLlm>(pensamento).Assinatura),
            texto => Assert.Equal("Vou conferir os valores.", Assert.IsType<TextoLlm>(texto).Texto),
            uso =>
            {
                var pedido = Assert.IsType<UsoDeFerramentaLlm>(uso);
                Assert.Equal("toolu_ficticio_01", pedido.Id);
                Assert.Equal("buscar_procedimentos", pedido.Nome);
                Assert.Equal("limpeza de pele", pedido.Entrada.GetProperty("termo").GetString());
            });
    }

    [Fact]
    public async Task GerarAsync_SegundaRodadaDoLoop_DevolveOAssistenteIntactoEOResultadoDaFerramenta()
    {
        var anthropic = new AnthropicFalsa(
            (HttpStatusCode.OK, RespostasDaAnthropic.PedidoDeFerramenta),
            (HttpStatusCode.OK, RespostasDaAnthropic.Texto("A limpeza de pele custa R$ 150,00.")));
        var cliente = CriarCliente(anthropic);
        var primeira = await cliente.GerarAsync(PedidoSimples(), Cancelamento);
        var uso = Assert.Single(primeira.UsosDeFerramenta);

        var segunda = PedidoSimples() with
        {
            Mensagens =
            [
                .. PedidoSimples().Mensagens,
                MensagemLlm.DoAssistente(primeira.Conteudo),
                MensagemLlm.DoUsuario(new ResultadoDeFerramentaLlm(uso.Id, """[{"nome":"Limpeza de pele","preco":"R$ 150,00"}]""")),
            ],
        };
        await cliente.GerarAsync(segunda, Cancelamento);

        var mensagens = anthropic.Ultima.Corpo!["messages"]!.AsArray();
        Assert.Equal(3, mensagens.Count);
        var assistente = mensagens[1]!;
        Assert.Equal("assistant", assistente["role"]!.GetValue<string>());
        Assert.Equal("thinking", assistente["content"]![0]!["type"]!.GetValue<string>());
        Assert.Equal("assinatura-ficticia", assistente["content"]![0]!["signature"]!.GetValue<string>());
        Assert.Equal("tool_use", assistente["content"]![2]!["type"]!.GetValue<string>());
        Assert.Equal("toolu_ficticio_01", assistente["content"]![2]!["id"]!.GetValue<string>());
        Assert.Equal("limpeza de pele", assistente["content"]![2]!["input"]!["termo"]!.GetValue<string>());
        var resultado = mensagens[2]!["content"]![0]!;
        Assert.Equal("tool_result", resultado["type"]!.GetValue<string>());
        Assert.Equal("toolu_ficticio_01", resultado["tool_use_id"]!.GetValue<string>());
        Assert.False(resultado["is_error"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("max_tokens", MotivoParada.LimiteDeTokens)]
    [InlineData("refusal", MotivoParada.Recusa)]
    [InlineData("pause_turn", MotivoParada.Pausa)]
    [InlineData("stop_sequence", MotivoParada.SequenciaDeParada)]
    [InlineData("motivo_que_ainda_nao_existe", MotivoParada.Outro)]
    public async Task GerarAsync_MotivoDeParada_TraduzParaOMotivoDaApplication(string stopReason, MotivoParada esperado)
    {
        var anthropic = new AnthropicFalsa((HttpStatusCode.OK, RespostasDaAnthropic.Texto("...", stopReason)));

        var resposta = await CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal(esperado, resposta.MotivoParada);
    }

    [Theory]
    [InlineData(429, "rate_limit_error")]
    [InlineData(500, "api_error")]
    [InlineData(529, "overloaded_error")]
    public async Task GerarAsync_ErroPassageiro_LancaFalhaTransitoria(int status, string tipo)
    {
        var anthropic = new AnthropicFalsa(((HttpStatusCode)status, RespostasDaAnthropic.Erro(tipo)));

        var falha = await Assert.ThrowsAsync<FalhaNaIaException>(() => CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento));

        Assert.True(falha.Transitoria);
        Assert.Equal(status, falha.StatusHttp);
    }

    [Theory]
    [InlineData(400, "invalid_request_error")]
    [InlineData(401, "authentication_error")]
    public async Task GerarAsync_PedidoOuChaveInvalidos_LancaFalhaDefinitiva(int status, string tipo)
    {
        var anthropic = new AnthropicFalsa(((HttpStatusCode)status, RespostasDaAnthropic.Erro(tipo)));

        var falha = await Assert.ThrowsAsync<FalhaNaIaException>(() => CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento));

        Assert.False(falha.Transitoria);
        Assert.Equal(status, falha.StatusHttp);
        Assert.Single(anthropic.Requisicoes);
    }

    [Fact]
    public async Task GerarAsync_QuedaDeRede_LancaFalhaTransitoria()
    {
        var anthropic = new AnthropicFalsa((HttpStatusCode.OK, RespostasDaAnthropic.Texto("Olá!")))
        {
            Excecao = new HttpRequestException("Conexão recusada."),
        };

        var falha = await Assert.ThrowsAsync<FalhaNaIaException>(() => CriarCliente(anthropic).GerarAsync(PedidoSimples(), Cancelamento));

        Assert.True(falha.Transitoria);
        Assert.Null(falha.StatusHttp);
    }

    [Fact]
    public async Task GerarAsync_SobrecargaQuePassa_OSdkTentaDeNovoEResponde()
    {
        var anthropic = new AnthropicFalsa(
            ((HttpStatusCode)529, RespostasDaAnthropic.Erro("overloaded_error")),
            (HttpStatusCode.OK, RespostasDaAnthropic.Texto("Olá!")));

        var resposta = await CriarCliente(anthropic, new() { ["Llm:Retentativas"] = "1" }).GerarAsync(PedidoSimples(), Cancelamento);

        Assert.Equal("Olá!", resposta.Texto);
        Assert.Equal(2, anthropic.Requisicoes.Count);
    }

    [Fact]
    public async Task GerarAsync_CanceladoPorQuemChamou_PropagaOCancelamento()
    {
        var anthropic = RespondeTexto("Olá!");
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CriarCliente(anthropic).GerarAsync(PedidoSimples(), cancelado.Token));
    }

    [Fact]
    public async Task GerarAsync_ResultadoDeFerramentaNaMensagemDoAssistente_LancaSemChamarAApi()
    {
        var anthropic = RespondeTexto("Olá!");
        var pedido = PedidoSimples() with
        {
            Mensagens = [.. PedidoSimples().Mensagens, MensagemLlm.DoAssistente([new ResultadoDeFerramentaLlm("toolu_1", "{}")])],
        };

        await Assert.ThrowsAsync<ArgumentException>(() => CriarCliente(anthropic).GerarAsync(pedido, Cancelamento));
        Assert.Empty(anthropic.Requisicoes);
    }

    [Fact]
    public async Task GerarAsync_EsquemaComChaveQueSeriaPerdida_LancaSemChamarAApi()
    {
        var anthropic = RespondeTexto("Olá!");
        var esquema = JsonSerializer.SerializeToElement(new { type = "object", properties = new { }, additionalProperties = false });
        var pedido = PedidoSimples() with { Ferramentas = [new FerramentaLlm("consultar_horarios", "Horários da clínica.", esquema)] };

        await Assert.ThrowsAsync<ArgumentException>(() => CriarCliente(anthropic).GerarAsync(pedido, Cancelamento));
        Assert.Empty(anthropic.Requisicoes);
    }

    private static PedidoLlm PedidoSimples() =>
        new(Sistema, [MensagemLlm.DoUsuario("Quanto custa a limpeza de pele?")]);

    private static AnthropicFalsa RespondeTexto(string texto) =>
        new((HttpStatusCode.OK, RespostasDaAnthropic.Texto(texto)));

    private static ILlmClient CriarCliente(AnthropicFalsa anthropic, Dictionary<string, string?>? extra = null)
    {
        var configuracao = new Dictionary<string, string?>
        {
            ["Llm:ApiKey"] = "chave-anthropic-ficticia",

            // Sem novas tentativas: os testes de erro não esperam a espera crescente do SDK.
            ["Llm:Retentativas"] = "0",
        };
        foreach (var (chave, valor) in extra ?? [])
        {
            configuracao[chave] = valor;
        }

        var services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(
                new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build(),
                "Host=localhost;Database=atendente_testes;Username=teste;Password=teste");

        // Troca só o "fio" do HttpClient: o resto continua vindo do AddInfrastructure.
        services.AddHttpClient<ILlmClient, AnthropicLlmClient>().ConfigurePrimaryHttpMessageHandler(() => anthropic);

        return services.BuildServiceProvider().GetRequiredService<ILlmClient>();
    }
}
