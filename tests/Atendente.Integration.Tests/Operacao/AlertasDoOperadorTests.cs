using Atendente.Application.Operacao;
using Atendente.Infrastructure;
using Atendente.Infrastructure.Operacao;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Operacao;

// A fila de alertas em memória, o silêncio entre alertas iguais e a escolha do canal; sem banco.
public class AlertasDoOperadorTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Clinica = Guid.CreateVersion7();

    private static readonly Guid OutraClinica = Guid.CreateVersion7();

    [Fact]
    public void Alertar_MesmoProblemaDentroDoSilencio_EnfileiraSoUmaVez()
    {
        var (alertas, relogio) = Criar();

        alertas.Alertar(new Alerta(TipoDeAlerta.FalhaNoAtendimento, Clinica, "primeira"));
        relogio.Avancar(TimeSpan.FromMinutes(29));
        alertas.Alertar(new Alerta(TipoDeAlerta.FalhaNoAtendimento, Clinica, "segunda"));

        Assert.Equal(["primeira"], Pendentes(alertas));
    }

    [Fact]
    public void Alertar_DepoisDoSilencio_EnfileiraDeNovo()
    {
        var (alertas, relogio) = Criar();

        alertas.Alertar(new Alerta(TipoDeAlerta.FalhaNoAtendimento, Clinica, "primeira"));
        relogio.Avancar(TimeSpan.FromMinutes(30));
        alertas.Alertar(new Alerta(TipoDeAlerta.FalhaNoAtendimento, Clinica, "segunda"));

        Assert.Equal(["primeira", "segunda"], Pendentes(alertas));
    }

    [Fact]
    public void Alertar_OutraClinicaOutroTipoOuOutroAgrupador_SaoProblemasDiferentes()
    {
        var (alertas, _) = Criar();

        alertas.Alertar(new Alerta(TipoDeAlerta.FilaTravada, Clinica, "mensagens") { Agrupador = "mensagens" });
        alertas.Alertar(new Alerta(TipoDeAlerta.FilaTravada, Clinica, "avisos") { Agrupador = "avisos-da-recepcao" });
        alertas.Alertar(new Alerta(TipoDeAlerta.FilaTravada, OutraClinica, "outra") { Agrupador = "mensagens" });
        alertas.Alertar(new Alerta(TipoDeAlerta.FalhaNaEntrega, Clinica, "entrega"));

        Assert.Equal(["mensagens", "avisos", "outra", "entrega"], Pendentes(alertas));
    }

    [Fact]
    public void Alertar_SilencioProprio_ValeNoLugarDoPadrao()
    {
        var (alertas, relogio) = Criar();

        alertas.Alertar(new Alerta(TipoDeAlerta.LimiteDeGasto, Clinica, "hoje") { Silencio = TimeSpan.FromDays(1) });
        relogio.Avancar(TimeSpan.FromHours(12));
        alertas.Alertar(new Alerta(TipoDeAlerta.LimiteDeGasto, Clinica, "de novo") { Silencio = TimeSpan.FromDays(1) });

        Assert.Equal(["hoje"], Pendentes(alertas));
    }

    [Fact]
    public void DescreverErro_MensagemLonga_CortaEMantemOTipo()
    {
        var descricao = Alerta.DescreverErro(new InvalidOperationException(new string('x', 1_000)));

        Assert.StartsWith("InvalidOperationException: xxx", descricao, StringComparison.Ordinal);
        Assert.Equal("InvalidOperationException: ".Length + Alerta.TamanhoMaximoDoErro + 1, descricao.Length);
    }

    [Fact]
    public void Canal_ComTokenEChat_UsaOTelegram_SemConfiguracao_UsaOLog()
    {
        using var comTelegram = Servicos(new()
        {
            ["Alertas:TelegramTokenDoBot"] = "123456:TOKEN-FICTICIO",
            ["Alertas:TelegramChatId"] = "987654321",
        });
        using var semTelegram = Servicos([]);

        using var escopoCom = comTelegram.CreateScope();
        using var escopoSem = semTelegram.CreateScope();
        Assert.IsType<CanalDeAlertasPeloTelegram>(escopoCom.ServiceProvider.GetRequiredService<ICanalDeAlertas>());
        Assert.IsType<CanalDeAlertasNoLog>(escopoSem.ServiceProvider.GetRequiredService<ICanalDeAlertas>());
    }

    [Fact]
    public void Opcoes_TokenSemChat_FalhaNaValidacao()
    {
        using var servicos = Servicos(new() { ["Alertas:TelegramTokenDoBot"] = "123456:TOKEN-FICTICIO" });

        var erro = Assert.Throws<OptionsValidationException>(
            () => servicos.GetRequiredService<IOptions<AlertasOptions>>().Value);
        Assert.Contains("juntos", erro.Message, StringComparison.Ordinal);
    }

    /// <summary>A Infrastructure registrada como na Api, sem banco: nada aqui abre conexão.</summary>
    private static ServiceProvider Servicos(Dictionary<string, string?> configuracao) =>
        new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(
                new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build(),
                "Host=nenhum;Database=nenhum")
            .BuildServiceProvider();

    private static (AlertasDoOperador Alertas, RelogioDeTeste Relogio) Criar()
    {
        var relogio = new RelogioDeTeste(Inicio);
        return (new AlertasDoOperador(relogio, Options.Create(new AlertasOptions()), NullLogger<AlertasDoOperador>.Instance), relogio);
    }

    private static List<string> Pendentes(AlertasDoOperador alertas)
    {
        var detalhes = new List<string>();
        while (alertas.Pendentes.TryRead(out var alerta))
        {
            detalhes.Add(alerta.Detalhe);
        }

        return detalhes;
    }
}
