using Atendente.Application.Ia;
using Atendente.Application.Uso;
using Atendente.Domain.Uso;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atendente.Application.Tests.Uso;

public class ContadorDeUsoTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private readonly RegistroFalso _registro = new();

    [Fact]
    public void DaIa_ModeloComPreco_TrazTokensECusto()
    {
        var contador = Contador(custo: 0.0042m);

        var incremento = contador.DaIa("claude-haiku-5-5", new UsoDeTokens(1_000, 200, 3_000, 400));

        Assert.Equal((1_000L, 200L, 3_000L, 400L), (incremento.TokensEntrada, incremento.TokensSaida, incremento.TokensCacheLeitura, incremento.TokensCacheEscrita));
        Assert.Equal(0.0042m, incremento.CustoEstimadoIaUsd);
    }

    [Fact]
    public void DaIa_ModeloSemPreco_ContaTokensComCustoZero()
    {
        var incremento = Contador(custo: null).DaIa("modelo-sem-preco", new UsoDeTokens(1_000, 200));

        Assert.Equal(1_000, incremento.TokensEntrada);
        Assert.Equal(0m, incremento.CustoEstimadoIaUsd);
    }

    [Fact]
    public void DaIa_UsoZero_NaoConsultaPreco()
    {
        var precos = new PrecosFalsos(0.5m);

        var incremento = new ContadorDeUso(_registro, precos, NullLogger<ContadorDeUso>.Instance).DaIa("claude-haiku-5-5", UsoDeTokens.Zero);

        Assert.True(incremento.EhVazio);
        Assert.Equal(0, precos.Consultas);
    }

    [Fact]
    public async Task RegistrarAsync_Incremento_PassaAdianteComOInstante()
    {
        var incremento = IncrementoDeUso.DeMensagensRecebidas(2);

        await Contador().RegistrarAsync(incremento, Agora, TestContext.Current.CancellationToken);

        var (gravado, quando) = Assert.Single(_registro.Somas);
        Assert.Equal(incremento, gravado);
        Assert.Equal(Agora, quando);
    }

    [Fact]
    public async Task RegistrarAsync_IncrementoVazio_NaoGrava()
    {
        await Contador().RegistrarAsync(IncrementoDeUso.Nenhum, Agora, TestContext.Current.CancellationToken);

        Assert.Empty(_registro.Somas);
    }

    [Fact]
    public async Task RegistrarAsync_BancoFalha_NaoDerrubaOAtendimento()
    {
        _registro.FalharCom = new InvalidOperationException("banco fora do ar");

        await Contador().RegistrarAsync(IncrementoDeUso.DeConversaIniciada(), Agora, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RegistrarAsync_Cancelado_DeixaOCancelamentoSubir()
    {
        _registro.FalharCom = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => Contador().RegistrarAsync(IncrementoDeUso.DeConversaIniciada(), Agora, TestContext.Current.CancellationToken));
    }

    private ContadorDeUso Contador(decimal? custo = 0m) =>
        new(_registro, new PrecosFalsos(custo), NullLogger<ContadorDeUso>.Instance);

    private sealed class RegistroFalso : IRegistroDeUso
    {
        public List<(IncrementoDeUso Incremento, DateTimeOffset Agora)> Somas { get; } = [];

        public Exception? FalharCom { get; set; }

        public Task SomarAsync(IncrementoDeUso incremento, DateTimeOffset agora, CancellationToken cancellationToken)
        {
            if (FalharCom is not null)
            {
                throw FalharCom;
            }

            Somas.Add((incremento, agora));
            return Task.CompletedTask;
        }
    }

    private sealed class PrecosFalsos(decimal? custo) : ITabelaDePrecosDaIa
    {
        public int Consultas { get; private set; }

        public decimal? CustoEmUsd(string modelo, UsoDeTokens uso)
        {
            Consultas++;
            return custo;
        }
    }
}
