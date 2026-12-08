using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class PoliticaDeTentativasTests
{
    [Theory]
    [InlineData(1, 10)]
    [InlineData(2, 20)]
    [InlineData(3, 40)]
    [InlineData(4, 80)]
    public void EsperaAposTentativa_EsperaInicialDe10s_DobraACadaFalha(int tentativa, int segundosEsperados)
    {
        var politica = new PoliticaDeTentativas(5, TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.FromSeconds(segundosEsperados), politica.EsperaAposTentativa(tentativa));
    }

    [Fact]
    public void EsperaAposTentativa_TentativaZero_LancaArgumentOutOfRangeException()
    {
        var politica = new PoliticaDeTentativas(5, TimeSpan.FromSeconds(10));

        Assert.Throws<ArgumentOutOfRangeException>(() => politica.EsperaAposTentativa(0));
    }

    [Fact]
    public void Construtor_ZeroTentativas_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PoliticaDeTentativas(0, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Construtor_EsperaZero_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PoliticaDeTentativas(5, TimeSpan.Zero));
    }
}
