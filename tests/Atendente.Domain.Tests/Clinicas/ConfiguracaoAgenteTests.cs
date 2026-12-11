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

    [Fact]
    public void Padrao_SemLimitesConfigurados_Usa50MensagensE10DolaresPorDia()
    {
        Assert.Null(ConfiguracaoAgente.Padrao.MensagensPorPacientePorDia);
        Assert.Null(ConfiguracaoAgente.Padrao.GastoDiarioMaximoUsd);
        Assert.Equal(50, ConfiguracaoAgente.Padrao.MensagensPorPacientePorDiaEmUso);
        Assert.Equal(10m, ConfiguracaoAgente.Padrao.GastoDiarioMaximoEmUsoUsd);
    }

    [Fact]
    public void Criar_LimitesInformados_SaoOsQueValem()
    {
        var configuracao = ConfiguracaoAgente.Criar(mensagensPorPacientePorDia: 20, gastoDiarioMaximoUsd: 2.5m);

        Assert.Equal(20, configuracao.MensagensPorPacientePorDiaEmUso);
        Assert.Equal(2.5m, configuracao.GastoDiarioMaximoEmUsoUsd);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(ConfiguracaoAgente.MensagensPorPacientePorDiaMaximo + 1)]
    public void Criar_MensagensPorDiaForaDoLimite_LancaArgumentOutOfRangeException(int mensagens)
    {
        var erro = Assert.Throws<ArgumentOutOfRangeException>(() => ConfiguracaoAgente.Criar(mensagensPorPacientePorDia: mensagens));

        Assert.Equal("mensagensPorPacientePorDia", erro.ParamName);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("10000.01")]
    public void Criar_GastoDiarioForaDoLimite_LancaArgumentOutOfRangeException(string gasto)
    {
        var valor = decimal.Parse(gasto, System.Globalization.CultureInfo.InvariantCulture);

        var erro = Assert.Throws<ArgumentOutOfRangeException>(() => ConfiguracaoAgente.Criar(gastoDiarioMaximoUsd: valor));

        Assert.Equal("gastoDiarioMaximoUsd", erro.ParamName);
    }

    [Fact]
    public void Criar_GastoDiarioComMaisDeDuasCasas_LancaArgumentException()
    {
        var erro = Assert.Throws<ArgumentException>(() => ConfiguracaoAgente.Criar(gastoDiarioMaximoUsd: 1.005m));

        Assert.Equal("gastoDiarioMaximoUsd", erro.ParamName);
    }
}
