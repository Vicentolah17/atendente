using Atendente.Application.Ia;
using Atendente.Application.Persistencia;
using Atendente.Application.Tenancy;
using Atendente.Application.Uso;
using Atendente.Domain.Uso;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Uso;

// A soma no Postgres (INSERT ... ON CONFLICT), o mês no fuso da clínica e a tabela de preços da configuração.
[Collection(ApiCollection.Nome)]
public class RegistroDeUsoTests(ApiComPostgresFactory postgres)
{
    // Quarta-feira, 09/12/2026, 14:30 em Palmas (America/Araguaina, UTC-3).
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static readonly DateOnly Dezembro = new(2026, 12, 1);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SomarAsync_PrimeiroUsoDoMes_CriaALinhaDoMes()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Somar(fila, IncrementoDeUso.DeMensagensRecebidas(2) + IncrementoDeUso.DaIa(1_000, 200, 3_000, 400, 0.0042m));

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal(fila.ClinicaId, uso.ClinicaId);
        Assert.Equal(Dezembro, uso.Mes);
        Assert.Equal(2, uso.MensagensRecebidas);
        Assert.Equal((1_000L, 200L, 3_000L, 400L), (uso.TokensEntrada, uso.TokensSaida, uso.TokensCacheLeitura, uso.TokensCacheEscrita));
        Assert.Equal(0.0042m, uso.CustoEstimadoIaUsd);
        Assert.Equal(Agora, uso.CriadoEm);
    }

    [Fact]
    public async Task SomarAsync_MesmoMes_SomaNaMesmaLinha()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Somar(fila, IncrementoDeUso.DeConversaIniciada() + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico));
        await Somar(fila, IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Utilidade) + IncrementoDeUso.DaIa(10, 5, 0, 0, 0.000123m), Agora.AddDays(3));

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal(1, uso.Conversas);
        Assert.Equal((1, 1, 0), (uso.MensagensServico, uso.MensagensUtilidade, uso.MensagensMarketing));
        Assert.Equal(2, uso.MensagensEnviadas);
        Assert.Equal(0.000123m, uso.CustoEstimadoIaUsd);
        Assert.Equal(Agora, uso.CriadoEm);
        Assert.Equal(Agora.AddDays(3), uso.AtualizadoEm);
    }

    [Fact]
    public async Task SomarAsync_NoiteDoUltimoDiaEmPalmas_ContaNoMesDaClinicaNaoNoDeUtc()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        // 01/12 às 01:00 em UTC ainda é 30/11 às 22:00 em Palmas.
        await Somar(fila, IncrementoDeUso.DeConversaIniciada(), new DateTimeOffset(2026, 12, 1, 1, 0, 0, TimeSpan.Zero));
        await Somar(fila, IncrementoDeUso.DeConversaIniciada(), new DateTimeOffset(2026, 12, 1, 3, 0, 0, TimeSpan.Zero));

        var usos = await Usos(fila);
        Assert.Equal([new DateOnly(2026, 11, 1), Dezembro], usos.Select(u => u.Mes).Order());
    }

    [Fact]
    public async Task SomarAsync_VariosWorkersAoMesmoTempo_NaoPerdeNenhumaParcela()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(
            () => Somar(fila, IncrementoDeUso.DeMensagensRecebidas(1) + IncrementoDeUso.DaIa(100, 10, 0, 0, 0.001m)))));

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal(40, uso.MensagensRecebidas);
        Assert.Equal(4_000, uso.TokensEntrada);
        Assert.Equal(0.04m, uso.CustoEstimadoIaUsd);
    }

    [Fact]
    public async Task SomarAsync_CustoDaIa_SomaNoGastoDoDiaDaClinica()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Somar(fila, IncrementoDeUso.DaIa(1_000, 100, 0, 0, 0.25m));
        await Somar(fila, IncrementoDeUso.DaIa(1_000, 100, 0, 0, 0.5m), Agora.AddHours(2));
        // 10/12 às 02:00 em UTC ainda é 09/12 às 23:00 em Palmas.
        await Somar(fila, IncrementoDeUso.DaIa(1_000, 100, 0, 0, 0.125m), new DateTimeOffset(2026, 12, 10, 2, 0, 0, TimeSpan.Zero));
        await Somar(fila, IncrementoDeUso.DaIa(1_000, 100, 0, 0, 1m), new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero));

        var gastos = await Gastos(fila);
        Assert.Equal(
            [(new DateOnly(2026, 12, 9), 0.875m), (new DateOnly(2026, 12, 10), 1m)],
            gastos.OrderBy(g => g.Dia).Select(g => (g.Dia, g.CustoEstimadoIaUsd)));
    }

    [Fact]
    public async Task SomarAsync_SemCustoDaIa_NaoCriaGastoDoDia()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await Somar(fila, IncrementoDeUso.DeMensagensRecebidas(3) + IncrementoDeUso.DaIa(1_000, 100, 0, 0, 0m));

        Assert.Empty(await Gastos(fila));
    }

    [Fact]
    public async Task SomarAsync_DuasClinicas_CadaUmaVeSoOProprioUso()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var outra = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());

        await Somar(fila, IncrementoDeUso.DeMensagensRecebidas(1));
        await Somar(fila, IncrementoDeUso.DeMensagensRecebidas(5), clinicaId: outra);

        Assert.Equal(1, Assert.Single(await Usos(fila)).MensagensRecebidas);
        Assert.Equal(5, Assert.Single(await Usos(fila, outra)).MensagensRecebidas);
    }

    [Fact]
    public async Task SomarAsync_SemClinicaNoEscopo_LancaTenantNaoDefinidoException()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await using var escopo = fila.Servicos.CreateAsyncScope();

        await Assert.ThrowsAsync<TenantNaoDefinidoException>(() => escopo.ServiceProvider.GetRequiredService<IRegistroDeUso>()
            .SomarAsync(IncrementoDeUso.DeConversaIniciada(), Agora, Cancelamento));
    }

    [Fact]
    public async Task CustoEmUsd_PrecoConfigurado_CalculaPorMilhaoDeTokens()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configuracaoExtra: Precos("claude-haiku-5-5", "1", "5", "0.1", "1.25"));

        var custo = fila.Servicos.GetRequiredService<ITabelaDePrecosDaIa>()
            .CustoEmUsd("claude-haiku-5-5", new UsoDeTokens(Entrada: 2_000_000, Saida: 100_000, CacheLeitura: 1_000_000, CacheEscrita: 400_000));

        // 2 × 1 + 0,1 × 5 + 1 × 0,1 + 0,4 × 1,25
        Assert.Equal(3.1m, custo);
    }

    [Theory]
    [InlineData("claude-haiku-5-5-20261001")]
    [InlineData("outro-modelo")]
    [InlineData("")]
    public async Task CustoEmUsd_ModeloSemPrecoExato_DevolveNulo(string modelo)
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configuracaoExtra: Precos("claude-haiku-5-5", "1", "5", "0.1", "1.25"));

        Assert.Null(fila.Servicos.GetRequiredService<ITabelaDePrecosDaIa>().CustoEmUsd(modelo, new UsoDeTokens(1_000, 100)));
    }

    [Fact]
    public async Task PrecosDaIa_PrecoNegativo_FalhaNaValidacao()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configuracaoExtra: Precos("claude-haiku-5-5", "-1", "5", "0.1", "1.25"));

        var erro = Assert.Throws<OptionsValidationException>(
            () => fila.Servicos.GetRequiredService<IOptionsMonitor<Infrastructure.Uso.PrecosDaIaOptions>>().CurrentValue);
        Assert.Contains("preço negativo", erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ContadorDeUso_ChamadaDaIa_GravaTokensECustoNoMes()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configuracaoExtra: Precos("claude-haiku-5-5", "1", "5", "0.1", "1.25"));

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contador = escopo.ServiceProvider.GetRequiredService<ContadorDeUso>();
            await contador.RegistrarAsync(contador.DaIa("claude-haiku-5-5", new UsoDeTokens(1_000_000, 100_000)), Agora, Cancelamento);
        }

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal(1_000_000, uso.TokensEntrada);
        Assert.Equal(1.5m, uso.CustoEstimadoIaUsd);
    }

    private static Dictionary<string, string?> Precos(string modelo, string entrada, string saida, string leitura, string escrita) => new()
    {
        [$"PrecosDaIa:Modelos:{modelo}:EntradaPorMilhao"] = entrada,
        [$"PrecosDaIa:Modelos:{modelo}:SaidaPorMilhao"] = saida,
        [$"PrecosDaIa:Modelos:{modelo}:LeituraDoCachePorMilhao"] = leitura,
        [$"PrecosDaIa:Modelos:{modelo}:EscritaNoCachePorMilhao"] = escrita,
    };

    private static async Task Somar(FilaDeTeste fila, IncrementoDeUso incremento, DateTimeOffset? quando = null, Guid? clinicaId = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        await escopo.ServiceProvider.GetRequiredService<IRegistroDeUso>().SomarAsync(incremento, quando ?? Agora, Cancelamento);
    }

    private static async Task<List<GastoDiario>> Gastos(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().GastosDiarios.AsNoTracking().ToListAsync(Cancelamento);
    }

    private static async Task<List<UsoMensal>> Usos(FilaDeTeste fila, Guid? clinicaId = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().UsosMensais.AsNoTracking().ToListAsync(Cancelamento);
    }
}
