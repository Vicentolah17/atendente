using Atendente.Domain.Atendimento;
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

    [Fact]
    public void CriarRecebida_DadosValidos_FicaNaConversaComoEntradaSemStatus()
    {
        var conversa = NovaConversa();

        var mensagem = Mensagem.CriarRecebida(conversa, "wamid.ficticio-0002", "text", "Quanto custa a limpeza de pele?", Agora);

        Assert.Equal(conversa.Id, mensagem.ConversaId);
        Assert.Equal(conversa.ClinicaId, mensagem.ClinicaId);
        Assert.Equal(DirecaoMensagem.Entrada, mensagem.Direcao);
        Assert.Equal("text", mensagem.Tipo);
        Assert.Equal("Quanto custa a limpeza de pele?", mensagem.Conteudo);
        Assert.Equal("wamid.ficticio-0002", mensagem.Wamid);
        Assert.Null(mensagem.StatusEntrega);
        Assert.Equal(Agora, mensagem.CriadaEm);
    }

    [Theory]
    [InlineData("", "text")]
    [InlineData("wamid.ficticio-0002", "")]
    public void CriarRecebida_WamidOuTipoVazio_LancaArgumentException(string wamid, string tipo)
    {
        Assert.ThrowsAny<ArgumentException>(() => Mensagem.CriarRecebida(NovaConversa(), wamid, tipo, "Oi", Agora));
    }

    [Fact]
    public void CriarTextoEnviado_ComConversa_FicaNaConversa()
    {
        var conversa = NovaConversa();

        var mensagem = Mensagem.CriarTextoEnviado("wamid.ficticio-0003", "Olá!", Agora, conversa);

        Assert.Equal(conversa.Id, mensagem.ConversaId);
        Assert.Equal(DirecaoMensagem.Saida, mensagem.Direcao);
    }

    [Fact]
    public void CriarTextoEnviado_SemConversa_DeixaAConversaVazia()
    {
        Assert.Null(NovaEnviada().ConversaId);
    }

    [Fact]
    public void RegistrarTokens_MensagemEnviada_GuardaEntradaESaida()
    {
        var mensagem = NovaEnviada();

        mensagem.RegistrarTokens(1200, 85);

        Assert.Equal(1200, mensagem.TokensEntrada);
        Assert.Equal(85, mensagem.TokensSaida);
    }

    [Fact]
    public void RegistrarTokens_MensagemRecebida_LancaInvalidOperationException()
    {
        var mensagem = Mensagem.CriarRecebida(NovaConversa(), "wamid.ficticio-0002", "text", "Oi", Agora);

        Assert.Throws<InvalidOperationException>(() => mensagem.RegistrarTokens(10, 10));
    }

    [Fact]
    public void RegistrarTokens_ValorNegativo_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NovaEnviada().RegistrarTokens(-1, 10));
    }

    private static Mensagem NovaEnviada() =>
        Mensagem.CriarTextoEnviado("wamid.ficticio-0001", "Oi", Agora);

    private static Conversa NovaConversa() =>
        Conversa.Iniciar(Paciente.Registrar("5563999990001", OrigemContato.WhatsApp, Agora), Agora);
}
