using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

// Cada teste cria um banco vazio só dele no container do Postgres, com relógio controlado pelo teste.
[Collection(ApiCollection.Nome)]
public class ProcessadorDaFilaTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessarProximaAsync_FilaVazia_DevolveFalse()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        Assert.False(await Processador(fila).ProcessarProximaAsync(Cancelamento));
    }

    [Fact]
    public async Task ProcessarProximaAsync_MensagemPendente_EntregaAoCasoDeUsoEMarcaProcessada()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = await fila.EnfileirarAsync("Quero marcar uma consulta", remetente: WebhookDeTeste.Remetente);

        Assert.True(await Processador(fila).ProcessarProximaAsync(Cancelamento));

        var recebida = Assert.Single(fila.CasoDeUso.Recebidas);
        Assert.Equal(wamid, recebida.Wamid);
        Assert.Equal("5563900000001", recebida.Remetente);
        Assert.Equal(WebhookDeTeste.PhoneNumberId, recebida.PhoneNumberId);
        Assert.Equal("text", recebida.Tipo);
        Assert.Equal("Quero marcar uma consulta", recebida.Texto);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Processada, gravada.Status);
        Assert.Equal(1, gravada.Tentativas);
    }

    [Fact]
    public async Task ProcessarProximaAsync_VariasPendentes_ProcessaAMaisAntigaPrimeiro()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var nova = await fila.EnfileirarAsync(quando: FilaDeTeste.Inicio);
        var antiga = await fila.EnfileirarAsync(quando: FilaDeTeste.Inicio.AddMinutes(-1));

        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        Assert.Equal(antiga, Assert.Single(fila.CasoDeUso.Recebidas).Wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, (await fila.BuscarAsync(nova)).Status);
    }

    [Fact]
    public async Task ProcessarProximaAsync_CasoDeUsoFalha_VoltaParaPendenteComEsperaEErroGravado()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.");

        Assert.True(await Processador(fila).ProcessarProximaAsync(Cancelamento));

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, gravada.Status);
        Assert.Equal(1, gravada.Tentativas);
        Assert.Equal(FilaDeTeste.Inicio.AddSeconds(10), gravada.ProximoProcessamentoEm);
        Assert.Equal("FalhaNoEnvioException: A Cloud API não respondeu dentro do tempo limite.", gravada.UltimoErro);
    }

    [Fact]
    public async Task ProcessarProximaAsync_AntesDaEsperaVencer_NaoPegaAMensagemDeNovo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new InvalidOperationException("falha");
        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        fila.Relogio.Avancar(TimeSpan.FromSeconds(9));

        Assert.False(await Processador(fila).ProcessarProximaAsync(Cancelamento));
    }

    [Fact]
    public async Task ProcessarProximaAsync_FalhaEmTodasAsTentativas_MarcaFalhouESaiDaFila()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new InvalidOperationException("falha");
        var esperas = new[] { 10, 20, 40, 80 };

        await Processador(fila).ProcessarProximaAsync(Cancelamento);
        foreach (var segundos in esperas)
        {
            fila.Relogio.Avancar(TimeSpan.FromSeconds(segundos));
            Assert.True(await Processador(fila).ProcessarProximaAsync(Cancelamento));
        }

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Falhou, gravada.Status);
        Assert.Equal(5, gravada.Tentativas);

        fila.Relogio.Avancar(TimeSpan.FromDays(1));
        Assert.False(await Processador(fila).ProcessarProximaAsync(Cancelamento));
    }

    [Fact]
    public async Task ProcessarProximaAsync_FalhaDeVez_AlertaOOperadorSemOTextoDoPaciente()
    {
        var avisar = new AvisarFalhaFalso();
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: s => s.AddSingleton<IAvisarFalhaNoAtendimento>(avisar));
        await fila.EnfileirarAsync("Quero marcar uma consulta");
        fila.CasoDeUso.FalharCom = new FalhaNaIaException("A IA recusou o pedido.", transitoria: false);

        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.FalhaNoAtendimento, alerta.Tipo);
        Assert.Equal(fila.ClinicaId, alerta.ClinicaId);
        Assert.Contains("FalhaNaIaException: A IA recusou o pedido.", alerta.Detalhe, StringComparison.Ordinal);
        Assert.DoesNotContain("consulta", alerta.Detalhe, StringComparison.Ordinal);
        Assert.Equal(1, avisar.Chamadas);
    }

    [Fact]
    public async Task ProcessarProximaAsync_FalhaQueAindaVaiSerTentada_NaoAlerta()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new InvalidOperationException("falha");

        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        Assert.Empty(fila.Alertas.Recebidos);
    }

    [Fact]
    public async Task ProcessarProximaAsync_NemOAvisoDeFalhaSai_AlertaPacienteSemResposta()
    {
        var avisar = new AvisarFalhaFalso { FalharCom = new InvalidOperationException("WhatsApp fora do ar") };
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: s => s.AddSingleton<IAvisarFalhaNoAtendimento>(avisar));
        await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new FalhaNaIaException("A IA recusou o pedido.", transitoria: false);

        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        Assert.Equal(
            [TipoDeAlerta.FalhaNoAtendimento, TipoDeAlerta.PacienteSemResposta],
            fila.Alertas.Recebidos.Select(a => a.Tipo));
        Assert.Contains("WhatsApp fora do ar", fila.Alertas.DoTipo(TipoDeAlerta.PacienteSemResposta)[0].Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessarProximaAsync_FalhaDepoisSucesso_TerminaProcessadaNaSegundaTentativa()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = await fila.EnfileirarAsync();
        fila.CasoDeUso.FalharCom = new InvalidOperationException("falha");
        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        fila.CasoDeUso.FalharCom = null;
        fila.Relogio.Avancar(TimeSpan.FromSeconds(10));
        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Processada, gravada.Status);
        Assert.Equal(2, gravada.Tentativas);
        Assert.Null(gravada.UltimoErro);
    }

    [Fact]
    public async Task ProcessarProximaAsync_WorkerCaiuComAMensagemReservada_OutroRetomaDepoisDoTempoLimite()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = await fila.EnfileirarAsync();
        await ReservarSemTerminar(fila);

        Assert.False(await Processador(fila).ProcessarProximaAsync(Cancelamento));

        fila.Relogio.Avancar(TimeSpan.FromMinutes(5));
        Assert.True(await Processador(fila).ProcessarProximaAsync(Cancelamento));

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Processada, gravada.Status);
        Assert.Equal(2, gravada.Tentativas);
    }

    [Fact]
    public async Task ProcessarProximaAsync_PayloadSemRemetente_ContaComoFalha()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamid = $"wamid.teste-{Guid.NewGuid():N}";
        await using (var escopo = fila.Servicos.CreateAsyncScope())
        {
            var payload = $$"""{"metadata":{"phone_number_id":"123"},"messages":[{"id":"{{wamid}}","type":"text"}]}""";
            await escopo.ServiceProvider.GetRequiredService<FilaDeEntrada>()
                .EnfileirarAsync(MensagemEntrada.Criar(fila.ClinicaId, wamid, FilaDeTeste.NovoRemetente(), payload, FilaDeTeste.Inicio), TimeSpan.Zero, Cancelamento);
        }

        await Processador(fila).ProcessarProximaAsync(Cancelamento);

        var gravada = await fila.BuscarAsync(wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, gravada.Status);
        Assert.Contains("messages[0].from", gravada.UltimoErro);
        Assert.Empty(fila.CasoDeUso.Recebidas);
    }

    [Fact]
    public async Task ProcessarProximaAsync_VariosWorkersAoMesmoTempo_CadaMensagemProcessadaUmaVezSo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var wamids = new List<string>();
        for (var i = 0; i < 30; i++)
        {
            wamids.Add(await fila.EnfileirarAsync());
        }

        var workers = Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            while (await Processador(fila).ProcessarProximaAsync(Cancelamento))
            {
            }
        }));
        await Task.WhenAll(workers);

        var processadas = fila.CasoDeUso.Recebidas.Select(m => m.Wamid).ToList();
        Assert.Equal(wamids.Count, processadas.Count);
        Assert.Equal(wamids.Order(), processadas.Order());
    }

    private static ProcessadorDaFila Processador(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<ProcessadorDaFila>();

    // Simula um worker que reservou a mensagem e caiu antes de terminar.
    private static async Task ReservarSemTerminar(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        var reservadas = await escopo.ServiceProvider.GetRequiredService<FilaDeEntrada>()
            .ReservarProximoGrupoAsync(fila.Relogio.GetUtcNow(), TimeSpan.FromMinutes(5), Cancelamento);
        Assert.NotEmpty(reservadas);
    }

    private sealed class AvisarFalhaFalso : IAvisarFalhaNoAtendimento
    {
        public int Chamadas { get; private set; }

        public Exception? FalharCom { get; init; }

        public Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
        {
            Chamadas++;
            return FalharCom is null ? Task.CompletedTask : Task.FromException(FalharCom);
        }
    }
}
