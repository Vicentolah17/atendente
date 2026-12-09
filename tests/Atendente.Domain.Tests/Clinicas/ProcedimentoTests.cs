using Atendente.Domain.Clinicas;

namespace Atendente.Domain.Tests.Clinicas;

public class ProcedimentoTests
{
    [Fact]
    public void Criar_DadosValidos_ComecaAtivo()
    {
        var procedimento = Procedimento.Criar("  Limpeza de pele ", " Sessão com extração. ", Preco.Fixo(150m), 60);

        Assert.Equal("Limpeza de pele", procedimento.Nome);
        Assert.Equal("Sessão com extração.", procedimento.Descricao);
        Assert.Equal(Preco.Fixo(150m), procedimento.Preco);
        Assert.Equal(60, procedimento.DuracaoEmMinutos);
        Assert.True(procedimento.Ativo);
    }

    [Fact]
    public void Criar_SemDescricaoNemDuracao_DeixaOsDoisVazios()
    {
        var procedimento = Procedimento.Criar("Avaliação", "   ", Preco.SobAvaliacao(), null);

        Assert.Null(procedimento.Descricao);
        Assert.Null(procedimento.DuracaoEmMinutos);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(Procedimento.DuracaoMaximaEmMinutos + 1)]
    public void Criar_DuracaoForaDoLimite_LancaArgumentOutOfRangeException(int duracao)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Procedimento.Criar("Drenagem", null, Preco.Fixo(120m), duracao));
    }

    [Fact]
    public void Criar_NomeVazio_LancaArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => Procedimento.Criar(" ", null, Preco.Fixo(120m), null));
    }

    [Fact]
    public void Atualizar_NovoPreco_SubstituiOAnterior()
    {
        var procedimento = Procedimento.Criar("Drenagem", null, Preco.Fixo(120m), 50);

        procedimento.Atualizar("Drenagem linfática", null, Preco.APartirDe(130m), 50);

        Assert.Equal("Drenagem linfática", procedimento.Nome);
        Assert.Equal(TipoPreco.APartirDe, procedimento.Preco.Tipo);
        Assert.Equal(130m, procedimento.Preco.Valor);
    }

    [Fact]
    public void Desativar_EDepoisReativar_VoltaAEstarAtivo()
    {
        var procedimento = Procedimento.Criar("Drenagem", null, Preco.Fixo(120m), 50);

        procedimento.Desativar();
        Assert.False(procedimento.Ativo);

        procedimento.Reativar();
        Assert.True(procedimento.Ativo);
    }

    [Fact]
    public void Preco_SobAvaliacao_NaoTemValor()
    {
        var preco = Preco.SobAvaliacao();

        Assert.Equal(TipoPreco.SobAvaliacao, preco.Tipo);
        Assert.Null(preco.Valor);
    }

    // decimal não pode ser argumento de atributo, por isso os valores vêm de TheoryData.
    public static TheoryData<decimal> ValoresForaDoLimite => [0m, -10m, Preco.ValorMaximo + 0.01m];

    [Theory]
    [MemberData(nameof(ValoresForaDoLimite))]
    public void Preco_ValorForaDoLimite_LancaArgumentOutOfRangeException(decimal valor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Preco.Fixo(valor));
        Assert.Throws<ArgumentOutOfRangeException>(() => Preco.APartirDe(valor));
    }

    [Fact]
    public void Preco_ValorComMaisDeDuasCasas_LancaArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Preco.Fixo(99.999m));
    }

    [Fact]
    public void Preco_MesmoTipoEValor_SaoIguais()
    {
        Assert.Equal(Preco.APartirDe(200m), Preco.APartirDe(200.00m));
        Assert.NotEqual(Preco.Fixo(200m), Preco.APartirDe(200m));
    }
}
