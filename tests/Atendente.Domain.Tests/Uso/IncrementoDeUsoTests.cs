using Atendente.Domain.Uso;

namespace Atendente.Domain.Tests.Uso;

public class IncrementoDeUsoTests
{
    [Fact]
    public void Soma_IncrementosDiferentes_JuntaCadaCampo()
    {
        var total = IncrementoDeUso.DeMensagensRecebidas(3)
            + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico)
            + IncrementoDeUso.DeConversaIniciada()
            + IncrementoDeUso.DaIa(1_000, 200, 5_000, 300, 0.0125m)
            + IncrementoDeUso.DaIa(10, 2, 0, 0, 0.0001m);

        Assert.Equal(3, total.MensagensRecebidas);
        Assert.Equal(1, total.MensagensServico);
        Assert.Equal(1, total.Conversas);
        Assert.Equal(1_010, total.TokensEntrada);
        Assert.Equal(202, total.TokensSaida);
        Assert.Equal(5_000, total.TokensCacheLeitura);
        Assert.Equal(300, total.TokensCacheEscrita);
        Assert.Equal(0.0126m, total.CustoEstimadoIaUsd);
    }

    [Theory]
    [InlineData(CategoriaMeta.Servico, 1, 0, 0)]
    [InlineData(CategoriaMeta.Utilidade, 0, 1, 0)]
    [InlineData(CategoriaMeta.Marketing, 0, 0, 1)]
    public void DeMensagemEnviada_Categoria_ContaNaColunaDela(CategoriaMeta categoria, int servico, int utilidade, int marketing)
    {
        var incremento = IncrementoDeUso.DeMensagemEnviada(categoria);

        Assert.Equal((servico, utilidade, marketing), (incremento.MensagensServico, incremento.MensagensUtilidade, incremento.MensagensMarketing));
    }

    [Fact]
    public void DeMensagemEnviada_CategoriaDesconhecida_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IncrementoDeUso.DeMensagemEnviada((CategoriaMeta)99));
    }

    [Fact]
    public void DeMensagensRecebidas_Negativo_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IncrementoDeUso.DeMensagensRecebidas(-1));
    }

    [Theory]
    [InlineData(-1, 0, 0, 0, 0)]
    [InlineData(0, -1, 0, 0, 0)]
    [InlineData(0, 0, -1, 0, 0)]
    [InlineData(0, 0, 0, -1, 0)]
    [InlineData(0, 0, 0, 0, -0.01)]
    public void DaIa_ValorNegativo_LancaArgumentOutOfRangeException(long entrada, long saida, long leitura, long escrita, double custo)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IncrementoDeUso.DaIa(entrada, saida, leitura, escrita, (decimal)custo));
    }

    [Fact]
    public void EhVazio_NenhumOuZeroMensagens_Verdadeiro()
    {
        Assert.True(IncrementoDeUso.Nenhum.EhVazio);
        Assert.True(IncrementoDeUso.DeMensagensRecebidas(0).EhVazio);
        Assert.False(IncrementoDeUso.DeConversaIniciada().EhVazio);
    }
}
