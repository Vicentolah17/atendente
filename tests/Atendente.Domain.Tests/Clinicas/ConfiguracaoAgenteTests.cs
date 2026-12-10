using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Tests.Clinicas;

public class ConfiguracaoAgenteTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Criar_TodosOsCampos_GuardaSemEspacosNasPontas()
    {
        var configuracao = ConfiguracaoAgente.Criar(
            nomeDoAgente: "  Lia ",
            tom: " Acolhedor ",
            regrasExtras: " Avaliação sempre presencial. ",
            modelo: " claude-sonnet-5-5 ",
            maxTokens: 4_000,
            linkDoAvisoDePrivacidade: " https://clinica-ficticia.example/privacidade ");

        Assert.Equal("Lia", configuracao.NomeDoAgente);
        Assert.Equal("Acolhedor", configuracao.Tom);
        Assert.Equal("Avaliação sempre presencial.", configuracao.RegrasExtras);
        Assert.Equal("claude-sonnet-5-5", configuracao.Modelo);
        Assert.Equal(4_000, configuracao.MaxTokens);
        Assert.Equal("https://clinica-ficticia.example/privacidade", configuracao.LinkDoAvisoDePrivacidade);
    }

    [Fact]
    public void Criar_TextosEmBranco_FicamVaziosEIguaisAoPadrao()
    {
        var configuracao = ConfiguracaoAgente.Criar(nomeDoAgente: " ", tom: "", regrasExtras: "\n", modelo: "  ", linkDoAvisoDePrivacidade: " ");

        Assert.Equal(ConfiguracaoAgente.Padrao, configuracao);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(ConfiguracaoAgente.MaxTokensPermitido + 1)]
    public void Criar_MaxTokensForaDoLimite_LancaArgumentOutOfRangeException(int maxTokens)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ConfiguracaoAgente.Criar(maxTokens: maxTokens));
    }

    [Fact]
    public void Criar_NomeMaiorQueOLimite_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ConfiguracaoAgente.Criar(nomeDoAgente: new string('a', ConfiguracaoAgente.TamanhoMaximoNome + 1)));
    }

    [Fact]
    public void Criar_RegrasExtrasMaioresQueOLimite_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ConfiguracaoAgente.Criar(regrasExtras: new string('a', ConfiguracaoAgente.TamanhoMaximoRegrasExtras + 1)));
    }

    [Theory]
    [InlineData("http://clinica-ficticia.example/privacidade")]
    [InlineData("clinica-ficticia.example/privacidade")]
    [InlineData("/privacidade")]
    [InlineData("javascript:alert(1)")]
    public void Criar_LinkQueNaoEHttps_LancaArgumentException(string link)
    {
        Assert.Throws<ArgumentException>(() => ConfiguracaoAgente.Criar(linkDoAvisoDePrivacidade: link));
    }

    [Fact]
    public void Clinica_RecemCriada_UsaAConfiguracaoPadrao()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Equal(ConfiguracaoAgente.Padrao, clinica.Agente);
    }

    [Fact]
    public void ConfigurarAgente_NovaConfiguracao_SubstituiAAnterior()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);
        clinica.ConfigurarAgente(ConfiguracaoAgente.Criar(nomeDoAgente: "Lia"));

        clinica.ConfigurarAgente(ConfiguracaoAgente.Criar(nomeDoAgente: "Davi", tom: "Direto"));

        Assert.Equal(ConfiguracaoAgente.Criar(nomeDoAgente: "Davi", tom: "Direto"), clinica.Agente);
    }

    [Fact]
    public void ConfigurarAgente_Nula_LancaArgumentNullException()
    {
        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", Agora);

        Assert.Throws<ArgumentNullException>(() => clinica.ConfigurarAgente(null!));
    }

    [Fact]
    public void AgendaEmUso_SemConfiguracao_EhASolicitacao()
    {
        Assert.Null(ConfiguracaoAgente.Padrao.Agenda);
        Assert.Equal(TipoAgenda.Solicitacao, ConfiguracaoAgente.Padrao.AgendaEmUso);
    }

    [Fact]
    public void Criar_AgendaEscolhida_GuardaEUsaElaMesma()
    {
        var configuracao = ConfiguracaoAgente.Criar(agenda: TipoAgenda.Solicitacao);

        Assert.Equal(TipoAgenda.Solicitacao, configuracao.Agenda);
        Assert.Equal(TipoAgenda.Solicitacao, configuracao.AgendaEmUso);
    }

    [Fact]
    public void Criar_AgendaDesconhecida_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ConfiguracaoAgente.Criar(agenda: (TipoAgenda)99));
    }
}
