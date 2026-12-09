using Atendente.Infrastructure;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.WhatsApp;

public class WhatsAppOptionsTests
{
    [Fact]
    public void AddInfrastructure_ConfiguracaoCompleta_CarregaOpcoes()
    {
        var opcoes = CarregarOpcoes(ConfiguracaoValida());

        Assert.Equal("verify-token-ficticio", opcoes.VerifyToken);
        Assert.Equal("app-secret-ficticio", opcoes.AppSecret);
        Assert.Equal("v26.0", opcoes.GraphApiVersion);
    }

    [Theory]
    [InlineData(nameof(WhatsAppOptions.VerifyToken))]
    [InlineData(nameof(WhatsAppOptions.AppSecret))]
    [InlineData(nameof(WhatsAppOptions.GraphApiVersion))]
    public void AddInfrastructure_CampoObrigatorioAusente_LancaOptionsValidationException(string campo)
    {
        var configuracao = ConfiguracaoValida();
        configuracao.Remove($"{WhatsAppOptions.Secao}:{campo}");

        var excecao = Assert.Throws<OptionsValidationException>(() => CarregarOpcoes(configuracao));

        Assert.Contains(campo, excecao.Message);
    }

    [Theory]
    [InlineData("26.0")]
    [InlineData("v26")]
    [InlineData("latest")]
    public void AddInfrastructure_GraphApiVersionForaDoFormato_LancaOptionsValidationException(string versao)
    {
        var configuracao = ConfiguracaoValida();
        configuracao[$"{WhatsAppOptions.Secao}:{nameof(WhatsAppOptions.GraphApiVersion)}"] = versao;

        Assert.Throws<OptionsValidationException>(() => CarregarOpcoes(configuracao));
    }

    [Fact]
    public async Task StartAsync_ConfiguracaoDoWhatsAppAusente_ImpedeOHostDeIniciar()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

        // Só o WhatsApp falta: a chave da IA está lá, para o erro ser só o deste teste.
        builder.Configuration["Llm:ApiKey"] = "chave-anthropic-ficticia";
        builder.Services.AddInfrastructure(builder.Configuration, ConnectionStringFicticia);
        using var host = builder.Build();

        var erro = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));
        Assert.Equal(typeof(WhatsAppOptions), erro.OptionsType);
    }

    // Nenhum teste daqui abre conexão: o DbContext só é registrado.
    private const string ConnectionStringFicticia = "Host=localhost;Database=atendente_testes;Username=teste;Password=teste";

    private static WhatsAppOptions CarregarOpcoes(Dictionary<string, string?> configuracao)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build();
        using var provider = new ServiceCollection()
            .AddInfrastructure(configuration, ConnectionStringFicticia)
            .BuildServiceProvider();

        return provider.GetRequiredService<IOptions<WhatsAppOptions>>().Value;
    }

    private static Dictionary<string, string?> ConfiguracaoValida() => new()
    {
        [$"{WhatsAppOptions.Secao}:{nameof(WhatsAppOptions.VerifyToken)}"] = "verify-token-ficticio",
        [$"{WhatsAppOptions.Secao}:{nameof(WhatsAppOptions.AppSecret)}"] = "app-secret-ficticio",
        [$"{WhatsAppOptions.Secao}:{nameof(WhatsAppOptions.GraphApiVersion)}"] = "v26.0",
    };
}
