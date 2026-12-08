using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class MensagemTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void CriarTextoEnviado_DadosValidos_ComecaAceitaComoSaida()
    {
        var mensagem = NovaEnviada();

        Assert.Equal(DirecaoMensagem.Saida, mensagem.Direcao);
        Assert.Equal("text", mensagem.Tipo);
        Assert.Equal("Oi", mensagem.Conteudo);
        Assert.Equal(StatusEntrega.Aceita, mensagem.StatusEntrega);
    }

    [Theory]
    [InlineData("", "Oi")]
    [InlineData("wamid.ficticio-0001", "")]
    public void CriarTextoEnviado_WamidOuTextoVazio_LancaArgumentException(string wamid, string texto)
    {
        Assert.ThrowsAny<ArgumentException>(() => Mensagem.CriarTextoEnviado(wamid, texto, Agora));
    }

    [Fact]
    public void AtualizarStatusEntrega_NaOrdem_PassaPorTodasAsEtapas()
    {
        var mensagem = NovaEnviada();

        Assert.True(mensagem.AtualizarStatusEntrega(StatusEntrega.Enviada, Agora));
        Assert.True(mensagem.AtualizarStatusEntrega(StatusEntrega.Entregue, Agora));
        Assert.True(mensagem.AtualizarStatusEntrega(StatusEntrega.Lida, Agora.AddMinutes(2)));

        Assert.Equal(StatusEntrega.Lida, mensagem.StatusEntrega);
        Assert.Equal(Agora.AddMinutes(2), mensagem.AtualizadaEm);
    }

    [Fact]
    public void AtualizarStatusEntrega_EntregueChegaDepoisDeLida_ContinuaLida()
    {
        var mensagem = NovaEnviada();
        mensagem.AtualizarStatusEntrega(StatusEntrega.Lida, Agora);

        Assert.False(mensagem.AtualizarStatusEntrega(StatusEntrega.Entregue, Agora));
        Assert.Equal(StatusEntrega.Lida, mensagem.StatusEntrega);
    }

    [Fact]
    public void AtualizarStatusEntrega_MesmoStatusDuasVezes_SoMudaNaPrimeira()
    {
        var mensagem = NovaEnviada();

        Assert.True(mensagem.AtualizarStatusEntrega(StatusEntrega.Entregue, Agora));
        Assert.False(mensagem.AtualizarStatusEntrega(StatusEntrega.Entregue, Agora));
    }

    [Fact]
    public void AtualizarStatusEntrega_Falhou_GuardaOMotivo()
    {
        var mensagem = NovaEnviada();
        mensagem.AtualizarStatusEntrega(StatusEntrega.Enviada, Agora);

        Assert.True(mensagem.AtualizarStatusEntrega(StatusEntrega.Falhou, Agora, "131026 Message undeliverable"));

        Assert.Equal(StatusEntrega.Falhou, mensagem.StatusEntrega);
        Assert.Equal("131026 Message undeliverable", mensagem.ErroEntrega);
    }

    [Fact]
    public void AtualizarStatusEntrega_DepoisDeFalhar_NaoMudaMais()
    {
        var mensagem = NovaEnviada();
        mensagem.AtualizarStatusEntrega(StatusEntrega.Falhou, Agora, "erro");

        Assert.False(mensagem.AtualizarStatusEntrega(StatusEntrega.Entregue, Agora));
        Assert.Equal(StatusEntrega.Falhou, mensagem.StatusEntrega);
    }

    [Fact]
    public void AtualizarStatusEntrega_FalhouDepoisDeLida_Ignora()
    {
        var mensagem = NovaEnviada();
        mensagem.AtualizarStatusEntrega(StatusEntrega.Lida, Agora);

        Assert.False(mensagem.AtualizarStatusEntrega(StatusEntrega.Falhou, Agora, "erro"));
        Assert.Equal(StatusEntrega.Lida, mensagem.StatusEntrega);
    }

    [Fact]
    public void AtualizarStatusEntrega_ErroMuitoLongo_GuardaSoOComeco()
    {
        var mensagem = NovaEnviada();

        mensagem.AtualizarStatusEntrega(StatusEntrega.Falhou, Agora, new string('x', Mensagem.TamanhoMaximoErro + 10));

        Assert.Equal(Mensagem.TamanhoMaximoErro, mensagem.ErroEntrega!.Length);
    }

    private static Mensagem NovaEnviada() =>
        Mensagem.CriarTextoEnviado("wamid.ficticio-0001", "Oi", Agora);
}
