using Atendente.Infrastructure;
using Atendente.Infrastructure.Ia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Ia;

public class LlmOptionsTests
{
    private const string ConnectionStringFicticia = "Host=localhost;Database=atendente_testes;Username=teste;Password=teste";

    [Fact]
    public void AddInfrastructure_SoAChave_UsaOsPadroes()
    {
        var opcoes = CarregarOpcoes(new() { ["Llm:ApiKey"] = "chave-anthropic-ficticia" });

        Assert.Equal("chave-anthropic-ficticia", opcoes.ApiKey);
        Assert.Equal("claude-haiku-5-5", opcoes.Modelo);
        Assert.Equal(16_000, opcoes.MaxTokens);
        Assert.Null(opcoes.Esforco);
        Assert.Equal(120, opcoes.TimeoutSegundos);
        Assert.Equal(2, opcoes.Retentativas);
        Assert.Equal("https://api.anthropic.com", opcoes.EnderecoBase);
    }

    [Fact]
    public void AddInfrastructure_SemChave_LancaOptionsValidationException()
    {
        var excecao = Assert.Throws<OptionsValidationException>(() => CarregarOpcoes([]));

        Assert.Contains(nameof(LlmOptions.ApiKey), excecao.Message);
    }

    [Theory]
    [InlineData("Llm:Esforco", "altissimo")]
    [InlineData("Llm:MaxTokens", "0")]
    [InlineData("Llm:TimeoutSegundos", "0")]
    [InlineData("Llm:Retentativas", "10")]
    [InlineData("Llm:EnderecoBase", "nao-e-url")]
    public void AddInfrastructure_ValorForaDoPermitido_LancaOptionsValidationException(string chave, string valor)
    {
        var configuracao = new Dictionary<string, string?> { ["Llm:ApiKey"] = "chave-anthropic-ficticia", [chave] = valor };

        Assert.Throws<OptionsValidationException>(() => CarregarOpcoes(configuracao));
    }

    [Fact]
    public async Task StartAsync_SemChaveDaIa_ImpedeOHostDeIniciar()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration["WhatsApp:VerifyToken"] = "verify-token-ficticio";
        builder.Configuration["WhatsApp:AppSecret"] = "app-secret-ficticio";
        builder.Configuration["WhatsApp:GraphApiVersion"] = "v26.0";
        builder.Services.AddInfrastructure(builder.Configuration, ConnectionStringFicticia);
        using var host = builder.Build();

        var erro = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));
        Assert.Equal(typeof(LlmOptions), erro.OptionsType);
    }

    private static LlmOptions CarregarOpcoes(Dictionary<string, string?> configuracao)
    {
        using var provider = new ServiceCollection()
            .AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build(), ConnectionStringFicticia)
            .BuildServiceProvider();

        return provider.GetRequiredService<IOptions<LlmOptions>>().Value;
    }
}
