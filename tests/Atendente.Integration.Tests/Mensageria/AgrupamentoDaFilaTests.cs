using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

// Mensagens seguidas do mesmo paciente esperam um pouco e são entregues juntas ao caso de uso.
[Collection(ApiCollection.Nome)]
public class AgrupamentoDaFilaTests(ApiComPostgresFactory postgres)
{
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(15);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessarProximaAsync_AntesDaEspera_NaoProcessa()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var remetente = FilaDeTeste.NovoRemetente();
        await Enfileirar(fila, "Oi", remetente);

        fila.Relogio.Avancar(Espera - TimeSpan.FromSeconds(1));

        Assert.False(await Processar(fila));
    }

    [Fact]
    public async Task ProcessarProximaAsync_MensagensSeguidasDoMesmoPaciente_EntregaJuntasNaOrdem()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "Oi", remetente);
        fila.Relogio.Avancar(TimeSpan.FromSeconds(1));
        var segunda = await Enfileirar(fila, "quanto custa a limpeza de pele?", remetente);

        fila.Relogio.Avancar(Espera);
        Assert.True(await Processar(fila));

        var grupo = Assert.Single(fila.CasoDeUso.Grupos);
        Assert.Equal([primeira, segunda], grupo.Select(m => m.Wamid));
        Assert.Equal(["Oi", "quanto custa a limpeza de pele?"], grupo.Select(m => m.Texto));
        Assert.Equal(StatusMensagemEntrada.Processada, (await fila.BuscarAsync(primeira)).Status);
        Assert.Equal(StatusMensagemEntrada.Processada, (await fila.BuscarAsync(segunda)).Status);
        Assert.False(await Processar(fila));
    }

    [Fact]
    public async Task EnfileirarAsync_NovaMensagemDoMesmoPaciente_EmpurraAEsperaDasAnteriores()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "Oi", remetente);
        fila.Relogio.Avancar(TimeSpan.FromSeconds(3));

        await Enfileirar(fila, "tudo bem?", remetente);

        Assert.Equal(FilaDeTeste.Inicio + TimeSpan.FromSeconds(3) + Espera, (await fila.BuscarAsync(primeira)).ProximoProcessamentoEm);

        // Na hora em que a primeira sairia sozinha, ainda espera a segunda.
        fila.Relogio.Avancar(TimeSpan.FromSeconds(2));
        Assert.False(await Processar(fila));
    }

    [Fact]
    public async Task EnfileirarAsync_PacienteQueNaoParaDeEscrever_RespondeDepoisDaEsperaMaxima()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "mensagem 0", remetente);
        for (var i = 1; i <= 4; i++)
        {
            fila.Relogio.Avancar(TimeSpan.FromSeconds(3));
            await Enfileirar(fila, $"mensagem {i}", remetente);
        }

        // Uma mensagem a cada 3 segundos: sem limite, a espera iria para 16 s; o limite segura em 15 s.
        Assert.Equal(FilaDeTeste.Inicio + EsperaMaxima, (await fila.BuscarAsync(primeira)).ProximoProcessamentoEm);

        fila.Relogio.Avancar(TimeSpan.FromSeconds(2));
        Assert.False(await Processar(fila));
        fila.Relogio.Avancar(TimeSpan.FromSeconds(1));
        Assert.True(await Processar(fila));

        // A primeira venceu; as outras do mesmo paciente vão junto, mesmo antes da espera delas.
        Assert.Equal(5, Assert.Single(fila.CasoDeUso.Grupos).Count);
    }

    [Fact]
    public async Task ProcessarProximaAsync_PacientesDiferentes_CadaUmNoSeuGrupo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await Enfileirar(fila, "Oi", FilaDeTeste.NovoRemetente());
        await Enfileirar(fila, "Olá", FilaDeTeste.NovoRemetente());
        fila.Relogio.Avancar(Espera);

        Assert.True(await Processar(fila));
        Assert.True(await Processar(fila));
        Assert.False(await Processar(fila));

        Assert.All(fila.CasoDeUso.Grupos, g => Assert.Single(g));
    }

    [Fact]
    public async Task ProcessarProximaAsync_MesmoTelefoneEmOutraClinica_NaoEntraNoGrupo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var telefoneDaOutra = ClinicasDeTeste.NovoPhoneNumberId();
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, telefoneDaOutra);
        var remetente = FilaDeTeste.NovoRemetente();
        await Enfileirar(fila, "Oi", remetente);
        await fila.EnfileirarAsync("Oi, outra clínica", clinicaId: outraClinica, phoneNumberId: telefoneDaOutra, remetente: remetente, esperaParaAgrupar: Espera);
        fila.Relogio.Avancar(Espera);

        Assert.True(await Processar(fila));
        Assert.True(await Processar(fila));

        Assert.All(fila.CasoDeUso.Grupos, g => Assert.Single(g));
    }

    [Fact]
    public async Task ProcessarProximaAsync_GrupoComFalha_TodasVoltamParaAFilaJuntas()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        fila.CasoDeUso.FalharCom = new HttpRequestException("Meta fora do ar");
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "Oi", remetente);
        var segunda = await Enfileirar(fila, "tem horário amanhã?", remetente);
        fila.Relogio.Avancar(Espera);

        Assert.True(await Processar(fila));

        var gravadas = new[] { await fila.BuscarAsync(primeira), await fila.BuscarAsync(segunda) };
        Assert.All(gravadas, m => Assert.Equal(StatusMensagemEntrada.Pendente, m.Status));
        Assert.All(gravadas, m => Assert.Equal(1, m.Tentativas));
        Assert.Contains("Meta fora do ar", gravadas[0].UltimoErro);

        // Na nova tentativa, saem juntas de novo.
        fila.CasoDeUso.FalharCom = null;
        fila.Relogio.Avancar(TimeSpan.FromMinutes(1));
        Assert.True(await Processar(fila));
        Assert.Equal(2, fila.CasoDeUso.Grupos.Last().Count);
    }

    [Fact]
    public async Task ProcessarProximaAsync_MensagemNovaDuranteONovoAtraso_EntraNoGrupoDaTentativa()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        fila.CasoDeUso.FalharCom = new HttpRequestException("Meta fora do ar");
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "Oi", remetente);
        fila.Relogio.Avancar(Espera);
        await Processar(fila);
        var esperaDaTentativa = (await fila.BuscarAsync(primeira)).ProximoProcessamentoEm;

        // A mensagem nova não adianta a nova tentativa da primeira.
        await Enfileirar(fila, "alguém aí?", remetente);
        Assert.Equal(esperaDaTentativa, (await fila.BuscarAsync(primeira)).ProximoProcessamentoEm);

        fila.CasoDeUso.FalharCom = null;
        fila.Relogio.Avancar(TimeSpan.FromMinutes(1));
        Assert.True(await Processar(fila));
        Assert.Equal(2, fila.CasoDeUso.Grupos.Last().Count);
    }

    [Fact]
    public async Task ProcessarProximaAsync_PacienteSendoAtendido_MensagemNovaEsperaOAtendimentoTerminar()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var remetente = FilaDeTeste.NovoRemetente();
        var primeira = await Enfileirar(fila, "Oi", remetente);
        fila.Relogio.Avancar(Espera);

        // Um worker reservou a primeira e ainda está respondendo.
        await using (var escopo = fila.Servicos.CreateAsyncScope())
        {
            await escopo.ServiceProvider.GetRequiredService<Infrastructure.Persistencia.FilaDeEntrada>()
                .ReservarProximoGrupoAsync(fila.Relogio.GetUtcNow(), TimeSpan.FromMinutes(5), Cancelamento);
        }

        var segunda = await Enfileirar(fila, "tem horário amanhã?", remetente);
        var deOutroPaciente = await Enfileirar(fila, "Olá", FilaDeTeste.NovoRemetente());
        fila.Relogio.Avancar(Espera);

        // O outro paciente é atendido; a segunda mensagem espera.
        Assert.True(await Processar(fila));
        Assert.False(await Processar(fila));
        Assert.Equal(deOutroPaciente, Assert.Single(Assert.Single(fila.CasoDeUso.Grupos)).Wamid);
        Assert.Equal(StatusMensagemEntrada.Pendente, (await fila.BuscarAsync(segunda)).Status);

        // Se o worker cair, o tempo limite vence e as duas saem juntas.
        fila.Relogio.Avancar(TimeSpan.FromMinutes(5));
        Assert.True(await Processar(fila));
        Assert.Equal([primeira, segunda], fila.CasoDeUso.Grupos.Last().Select(m => m.Wamid));
    }

    private static Task<string> Enfileirar(FilaDeTeste fila, string texto, string remetente) =>
        fila.EnfileirarAsync(texto, remetente: remetente, esperaParaAgrupar: Espera, esperaMaxima: EsperaMaxima);

    private static Task<bool> Processar(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<ProcessadorDaFila>().ProcessarProximaAsync(Cancelamento);
}
