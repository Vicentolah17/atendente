using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class MensagemEntradaTests
{
    private const string Wamid = "wamid.ficticio-0001";
    private const string Payload = """{"from":"5563900000000","type":"text","text":{"body":"Oi"}}""";

    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Criar_DadosValidos_ComecaPendenteSemTentativas()
    {
        var mensagem = MensagemEntrada.Criar(Wamid, Payload, Agora);

        Assert.Equal(Wamid, mensagem.Wamid);
        Assert.Equal(Payload, mensagem.PayloadBruto);
        Assert.Equal(StatusMensagemEntrada.Pendente, mensagem.Status);
        Assert.Equal(0, mensagem.Tentativas);
    }

    [Fact]
    public void Criar_DadosValidos_FicaDisponivelParaProcessarNaHora()
    {
        var mensagem = MensagemEntrada.Criar(Wamid, Payload, Agora);

        Assert.Equal(Agora, mensagem.ProximoProcessamentoEm);
        Assert.Equal(Agora, mensagem.CriadaEm);
        Assert.Equal(Agora, mensagem.AtualizadaEm);
    }

    [Fact]
    public void Criar_HorarioComFusoDePalmas_GuardaEmUtc()
    {
        var agoraEmPalmas = new DateTimeOffset(2026, 12, 8, 11, 30, 0, TimeSpan.FromHours(-3));

        var mensagem = MensagemEntrada.Criar(Wamid, Payload, agoraEmPalmas);

        Assert.Equal(TimeSpan.Zero, mensagem.CriadaEm.Offset);
        Assert.Equal(Agora, mensagem.CriadaEm);
    }

    [Fact]
    public void Criar_DuasMensagens_GeraIdsDiferentesEmOrdemDeCriacao()
    {
        var primeira = MensagemEntrada.Criar("wamid.ficticio-0001", Payload, Agora);
        var segunda = MensagemEntrada.Criar("wamid.ficticio-0002", Payload, Agora.AddSeconds(1));

        Assert.NotEqual(primeira.Id, segunda.Id);
        Assert.True(primeira.Id.CompareTo(segunda.Id) < 0);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_WamidVazio_LancaArgumentException(string wamid)
    {
        Assert.ThrowsAny<ArgumentException>(() => MensagemEntrada.Criar(wamid, Payload, Agora));
    }

    [Fact]
    public void Criar_WamidAcimaDoTamanhoMaximo_LancaArgumentOutOfRangeException()
    {
        var wamid = new string('a', MensagemEntrada.TamanhoMaximoWamid + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => MensagemEntrada.Criar(wamid, Payload, Agora));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_PayloadVazio_LancaArgumentException(string payload)
    {
        Assert.ThrowsAny<ArgumentException>(() => MensagemEntrada.Criar(Wamid, payload, Agora));
    }
}
