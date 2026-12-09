using System.Text.Json;
using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Ia;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atendente.Application.Tests.Agente;

public class LoopDeFerramentasTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);
    private static readonly JsonElement EntradaVazia = JsonSerializer.SerializeToElement(new { });

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecutarAsync_RespostaSemFerramenta_DevolveOTextoNumaRodada()
    {
        var llm = new LlmFalso(Texto("Olá! Como posso ajudar?"));

        var resposta = await Loop(llm, new FerramentaFalsa("buscar")).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        Assert.Equal("Olá! Como posso ajudar?", resposta.Texto);
        Assert.Equal(MotivoParada.Fim, resposta.MotivoParada);
        Assert.Equal(1, resposta.Rodadas);
        Assert.Equal("claude-haiku-5-5", resposta.Modelo);
        Assert.Single(llm.Pedidos);
    }

    [Fact]
    public async Task ExecutarAsync_QualquerPedido_OfereceAsFerramentasRegistradasEMantemModeloELimite()
    {
        var llm = new LlmFalso(Texto("Olá!"));
        var outra = new FerramentaLlm("nao_registrada", "Não deve ir.", EntradaVazia);
        var pedido = Pedido() with { Ferramentas = [outra], Modelo = "claude-sonnet-5-5", MaxTokens = 2_000 };

        await Loop(llm, new FerramentaFalsa("buscar"), new FerramentaFalsa("horarios")).ExecutarAsync(pedido, Contexto(), Cancelamento);

        var enviado = Assert.Single(llm.Pedidos);
        Assert.Equal(["buscar", "horarios"], enviado.Ferramentas.Select(f => f.Nome));
        Assert.Equal("claude-sonnet-5-5", enviado.Modelo);
        Assert.Equal(2_000, enviado.MaxTokens);
        Assert.Equal(pedido.Sistema, enviado.Sistema);
    }

    [Fact]
    public async Task ExecutarAsync_PedidoDeFerramenta_ExecutaEDevolveOResultadoNaRodadaSeguinte()
    {
        var pensamento = new PensamentoLlm("", "assinatura-ficticia");
        var uso = new UsoDeFerramentaLlm("toolu_1", "buscar", JsonSerializer.SerializeToElement(new { termo = "limpeza" }));
        var llm = new LlmFalso(Ferramentas([pensamento, new TextoLlm("Vou ver."), uso]), Texto("Custa R$ 150,00."));
        var buscar = new FerramentaFalsa("buscar", _ => """{"preco":"R$ 150,00"}""");

        var resposta = await Loop(llm, buscar).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        Assert.Equal("Custa R$ 150,00.", resposta.Texto);
        Assert.Equal(2, resposta.Rodadas);
        Assert.Equal("limpeza", Assert.Single(buscar.Entradas).GetProperty("termo").GetString());

        var segunda = llm.Pedidos[1].Mensagens;
        Assert.Equal(3, segunda.Count);
        var assistente = segunda[1];
        Assert.Equal(PapelLlm.Assistente, assistente.Papel);
        Assert.Equal([pensamento, new TextoLlm("Vou ver."), uso], assistente.Conteudo);
        var resultado = Assert.IsType<ResultadoDeFerramentaLlm>(Assert.Single(segunda[2].Conteudo));
        Assert.Equal(new ResultadoDeFerramentaLlm("toolu_1", """{"preco":"R$ 150,00"}"""), resultado);
    }

    [Fact]
    public async Task ExecutarAsync_VariasFerramentasNaMesmaRodada_ResultadosVoltamJuntosNaOrdem()
    {
        var llm = new LlmFalso(
            Ferramentas([new UsoDeFerramentaLlm("toolu_1", "horarios", EntradaVazia), new UsoDeFerramentaLlm("toolu_2", "buscar", EntradaVazia)]),
            Texto("Pronto."));

        await Loop(llm, new FerramentaFalsa("buscar", _ => "b"), new FerramentaFalsa("horarios", _ => "h")).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        var resultados = llm.Pedidos[1].Mensagens[^1].Conteudo.Cast<ResultadoDeFerramentaLlm>();
        Assert.Equal([("toolu_1", "h"), ("toolu_2", "b")], resultados.Select(r => (r.UsoId, r.Conteudo)));
    }

    [Fact]
    public async Task ExecutarAsync_VariasRodadas_SomaOsTokensDeTodas()
    {
        var llm = new LlmFalso(
            Ferramentas([new UsoDeFerramentaLlm("toolu_1", "buscar", EntradaVazia)], new UsoDeTokens(100, 10, 1_000, 50)),
            Texto("Pronto.", new UsoDeTokens(200, 20, 1_000, 0)));

        var resposta = await Loop(llm, new FerramentaFalsa("buscar")).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        Assert.Equal(new UsoDeTokens(300, 30, 2_000, 50), resposta.Uso);
    }

    [Fact]
    public async Task ExecutarAsync_FerramentaQueNaoExiste_DevolveErroParaAIa()
    {
        var llm = new LlmFalso(Ferramentas([new UsoDeFerramentaLlm("toolu_1", "apagar_tudo", EntradaVazia)]), Texto("Desculpe."));

        await Loop(llm, new FerramentaFalsa("buscar")).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        var resultado = Assert.IsType<ResultadoDeFerramentaLlm>(Assert.Single(llm.Pedidos[1].Mensagens[^1].Conteudo));
        Assert.True(resultado.Erro);
        Assert.Contains("apagar_tudo", resultado.Conteudo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutarAsync_EntradaInvalida_DevolveAMensagemComoErroParaAIaCorrigir()
    {
        var llm = new LlmFalso(Ferramentas([new UsoDeFerramentaLlm("toolu_1", "buscar", EntradaVazia)]), Texto("Ok."));
        var buscar = new FerramentaFalsa("buscar", _ => throw new EntradaInvalidaException("O campo termo deve ser texto."));

        await Loop(llm, buscar).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        var resultado = Assert.IsType<ResultadoDeFerramentaLlm>(Assert.Single(llm.Pedidos[1].Mensagens[^1].Conteudo));
        Assert.Equal(new ResultadoDeFerramentaLlm("toolu_1", "O campo termo deve ser texto.", Erro: true), resultado);
    }

    [Fact]
    public async Task ExecutarAsync_FalhaInesperadaNaFerramenta_Propaga()
    {
        var llm = new LlmFalso(Ferramentas([new UsoDeFerramentaLlm("toolu_1", "buscar", EntradaVazia)]));
        var buscar = new FerramentaFalsa("buscar", _ => throw new InvalidOperationException("Banco fora do ar."));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Loop(llm, buscar).ExecutarAsync(Pedido(), Contexto(), Cancelamento));
    }

    [Fact]
    public async Task ExecutarAsync_FerramentasSemFim_ParaNoLimiteSemExecutarAUltima()
    {
        var llm = new LlmFalso(Ferramentas([new UsoDeFerramentaLlm("toolu_x", "buscar", EntradaVazia)]));
        var buscar = new FerramentaFalsa("buscar");

        var falha = await Assert.ThrowsAsync<FalhaNaIaException>(() => Loop(llm, buscar).ExecutarAsync(Pedido(), Contexto(), Cancelamento));

        Assert.False(falha.Transitoria);
        Assert.Equal(LoopDeFerramentas.MaximoDeRodadas, llm.Pedidos.Count);
        Assert.Equal(LoopDeFerramentas.MaximoDeRodadas - 1, buscar.Entradas.Count);
    }

    [Theory]
    [InlineData(MotivoParada.Recusa)]
    [InlineData(MotivoParada.LimiteDeTokens)]
    public async Task ExecutarAsync_ParadaQueNaoEFerramenta_DevolveComOMotivo(MotivoParada motivo)
    {
        var llm = new LlmFalso(Texto("", motivo: motivo));

        var resposta = await Loop(llm, new FerramentaFalsa("buscar")).ExecutarAsync(Pedido(), Contexto(), Cancelamento);

        Assert.Equal(motivo, resposta.MotivoParada);
    }

    [Fact]
    public async Task ExecutarAsync_AFerramentaRecebeOContextoDoAtendimento()
    {
        var contexto = Contexto();
        var llm = new LlmFalso(Ferramentas([new UsoDeFerramentaLlm("toolu_1", "buscar", EntradaVazia)]), Texto("Ok."));
        var buscar = new FerramentaFalsa("buscar");

        await Loop(llm, buscar).ExecutarAsync(Pedido(), contexto, Cancelamento);

        Assert.Same(contexto, Assert.Single(buscar.Contextos));
    }

    [Fact]
    public void Construtor_DuasFerramentasComOMesmoNome_LancaInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() => Loop(new LlmFalso(), new FerramentaFalsa("buscar"), new FerramentaFalsa("buscar")));
    }

    private static LoopDeFerramentas Loop(ILlmClient llm, params IFerramentaDoAgente[] ferramentas) =>
        new(llm, ferramentas, NullLogger<LoopDeFerramentas>.Instance);

    private static PedidoLlm Pedido() => new("Sistema fictício.", [MensagemLlm.DoUsuario("Quanto custa a limpeza de pele?")]);

    private static ContextoDasFerramentas Contexto()
    {
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
        return new ContextoDasFerramentas(Clinica.Criar("Clínica Fictícia", "Estética", Agora), paciente, Conversa.Iniciar(paciente, Agora), Agora);
    }

    private static RespostaLlm Texto(string texto, UsoDeTokens? uso = null, MotivoParada motivo = MotivoParada.Fim) =>
        new("msg_1", "claude-haiku-5-5", [new TextoLlm(texto)], motivo, uso ?? new UsoDeTokens(10, 5));

    private static RespostaLlm Ferramentas(IReadOnlyList<BlocoLlm> conteudo, UsoDeTokens? uso = null) =>
        new("msg_2", "claude-haiku-5-5", conteudo, MotivoParada.UsoDeFerramenta, uso ?? new UsoDeTokens(10, 5));

    /// <summary>Responde em ordem; a última resposta se repete.</summary>
    private sealed class LlmFalso(params RespostaLlm[] respostas) : ILlmClient
    {
        private int _proxima;

        public List<PedidoLlm> Pedidos { get; } = [];

        public Task<RespostaLlm> GerarAsync(PedidoLlm pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            var resposta = respostas[Math.Min(_proxima, respostas.Length - 1)];
            _proxima++;

            return Task.FromResult(resposta);
        }
    }

    private sealed class FerramentaFalsa(string nome, Func<JsonElement, string>? executar = null) : IFerramentaDoAgente
    {
        public FerramentaLlm Definicao { get; } = new(nome, $"Ferramenta falsa {nome}.", JsonSerializer.SerializeToElement(new { type = "object" }));

        public List<JsonElement> Entradas { get; } = [];

        public List<ContextoDasFerramentas> Contextos { get; } = [];

        public Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken)
        {
            Entradas.Add(entrada);
            Contextos.Add(contexto);

            return Task.FromResult((executar ?? (_ => "{}"))(entrada));
        }
    }
}
