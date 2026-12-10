using Atendente.Application.Agente;
using Atendente.Application.Ia;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agente;

// O histórico lido do Postgres e o resumo gravado na conversa, com a IA falsa.
[Collection(ApiCollection.Nome)]
public class HistoricoDaConversaComBancoTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private const string ResumoGerado = "Paciente quer limpeza de pele e prefere sábado de manhã.";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MontarAsync_PoucasMensagens_DevolveTodasSemChamarAIA()
    {
        var (fila, llm) = await CriarAsync();
        var conversaId = await GravarConversaAsync(fila, 5);

        var (historico, conversa) = await MontarAsync(fila, conversaId);

        Assert.Empty(llm.Pedidos);
        Assert.Equal(UsoDeTokens.Zero, historico.UsoDoResumo);
        Assert.Equal(5, historico.Mensagens.Count);
        Assert.Equal("pergunta 0", Assert.IsType<TextoLlm>(Assert.Single(historico.Mensagens[0].Conteudo)).Texto);
        Assert.Null(conversa.Resumo);
    }

    [Fact]
    public async Task MontarAsync_AcimaDoLimite_ResumeAsAntigasEGuardaAteOndeOResumoVai()
    {
        var (fila, llm) = await CriarAsync();
        var conversaId = await GravarConversaAsync(fila, HistoricoDaConversa.LimiteSemResumo + 1);

        var (historico, conversa) = await MontarAsync(fila, conversaId);

        var pedido = Assert.Single(llm.Pedidos);
        Assert.Contains("Você resume conversas", pedido.Sistema, StringComparison.Ordinal);
        Assert.Equal(HistoricoDaConversa.MaxTokensDoResumo, pedido.MaxTokens);
        var enviado = Assert.IsType<TextoLlm>(Assert.Single(Assert.Single(pedido.Mensagens).Conteudo)).Texto;
        Assert.Contains("Paciente: pergunta 0", enviado, StringComparison.Ordinal);
        Assert.Contains("Atendente: resposta 1", enviado, StringComparison.Ordinal);

        // 31 mensagens: as 12 primeiras (0 a 11) vão para o resumo e as 19 seguintes ficam inteiras.
        Assert.Equal(ResumoGerado, conversa.Resumo);
        Assert.Equal(Agora.AddSeconds(11), conversa.ResumoAte);
        Assert.Equal(new UsoDeTokens(900, 60), historico.UsoDoResumo);
        Assert.Equal(19, historico.Mensagens.Sum(m => m.Conteudo.Count));
        Assert.Equal("pergunta 12", Assert.IsType<TextoLlm>(historico.Mensagens[0].Conteudo[0]).Texto);
    }

    [Fact]
    public async Task MontarAsync_DepoisDoResumo_LeSoAsMensagensQueFicaramDeFora()
    {
        var (fila, llm) = await CriarAsync();
        var conversaId = await GravarConversaAsync(fila, HistoricoDaConversa.LimiteSemResumo + 1);
        await MontarAsync(fila, conversaId);

        var (historico, conversa) = await MontarAsync(fila, conversaId);

        Assert.Single(llm.Pedidos);
        Assert.Equal(19, historico.Mensagens.Sum(m => m.Conteudo.Count));
        Assert.Equal(Agora.AddSeconds(11), conversa.ResumoAte);
    }

    [Fact]
    public async Task MontarAsync_ResumoCortadoPelaIA_MantemOResumoAntigoEDevolveTodas()
    {
        var (fila, llm) = await CriarAsync(MotivoParada.LimiteDeTokens);
        var conversaId = await GravarConversaAsync(fila, HistoricoDaConversa.LimiteSemResumo + 1);

        var (historico, conversa) = await MontarAsync(fila, conversaId);

        Assert.Single(llm.Pedidos);
        Assert.Null(conversa.Resumo);
        Assert.Null(conversa.ResumoAte);
        Assert.Equal(HistoricoDaConversa.LimiteSemResumo + 1, historico.Mensagens.Sum(m => m.Conteudo.Count));

        // O que a tentativa custou continua sendo contado.
        Assert.Equal(new UsoDeTokens(900, 60), historico.UsoDoResumo);
    }

    [Fact]
    public async Task MontarAsync_OutraConversa_NaoEntraNoHistorico()
    {
        var (fila, _) = await CriarAsync();
        var conversaId = await GravarConversaAsync(fila, 3);
        await GravarConversaAsync(fila, 5, "5563900000002");

        var (historico, _) = await MontarAsync(fila, conversaId);

        Assert.Equal(3, historico.Mensagens.Sum(m => m.Conteudo.Count));
    }

    private async Task<(FilaDeTeste Fila, LlmFalso Llm)> CriarAsync(MotivoParada parada = MotivoParada.Fim)
    {
        var llm = new LlmFalso(new RespostaLlm("msg_resumo", "claude-haiku-5-5", [new TextoLlm(ResumoGerado)], parada, new UsoDeTokens(900, 60)));
        var fila = await FilaDeTeste.CriarAsync(
            postgres,
            configuracaoExtra: new() { ["Llm:ApiKey"] = "chave-anthropic-ficticia" },
            configurar: services => services.AddSingleton<ILlmClient>(llm));

        return (fila, llm);
    }

    // Paciente e atendente alternados, um segundo entre cada mensagem; termina no paciente se a quantidade for ímpar.
    private static async Task<Guid> GravarConversaAsync(FilaDeTeste fila, int quantidade, string telefone = "5563900000001")
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, Agora);
        var conversa = Conversa.Iniciar(paciente, Agora);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        for (var i = 0; i < quantidade; i++)
        {
            var quando = Agora.AddSeconds(i);
            var wamid = $"wamid.historico-{Guid.NewGuid():N}";
            contexto.Mensagens.Add(i % 2 == 0
                ? Mensagem.CriarRecebida(conversa, wamid, "text", $"pergunta {i}", quando)
                : Mensagem.CriarTextoEnviado(wamid, $"resposta {i}", quando, conversa));
        }

        await contexto.SaveChangesAsync(Cancelamento);
        return conversa.Id;
    }

    // Como o agente vai usar: carrega a conversa, monta o histórico e grava o resumo, se mudou.
    private static async Task<(HistoricoMontado Historico, Conversa Conversa)> MontarAsync(FilaDeTeste fila, Guid conversaId)
    {
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var conversa = await contexto.Conversas.SingleAsync(c => c.Id == conversaId, Cancelamento);

            var historico = await escopo.ServiceProvider.GetRequiredService<HistoricoDaConversa>()
                .MontarAsync(conversa, modelo: null, Cancelamento);
            await contexto.SaveChangesAsync(Cancelamento);

            await using var leitura = fila.CriarEscopoDaClinica();
            var gravada = await leitura.ServiceProvider.GetRequiredService<AppDbContext>()
                .Conversas.AsNoTracking().SingleAsync(c => c.Id == conversaId, Cancelamento);

            return (historico, gravada);
        }
    }

    private sealed class LlmFalso(RespostaLlm resposta) : ILlmClient
    {
        public List<PedidoLlm> Pedidos { get; } = [];

        public Task<RespostaLlm> GerarAsync(PedidoLlm pedido, CancellationToken cancellationToken)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(resposta);
        }
    }
}
