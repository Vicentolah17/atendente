using Atendente.Domain.Mensageria;

namespace Atendente.Domain.Tests.Mensageria;

public class MensagemEntradaTests
{
    private const string Wamid = "wamid.ficticio-0001";
    private const string Payload = """{"from":"5563900000000","type":"text","text":{"body":"Oi"}}""";

    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    private static readonly Guid ClinicaId = Guid.CreateVersion7(Agora);

    [Fact]
    public void Criar_DadosValidos_ComecaPendenteSemTentativas()
    {
        var mensagem = MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", Payload, Agora);

        Assert.Equal(ClinicaId, mensagem.ClinicaId);
        Assert.Equal(Wamid, mensagem.Wamid);
        Assert.Equal(Payload, mensagem.PayloadBruto);
        Assert.Equal(StatusMensagemEntrada.Pendente, mensagem.Status);
        Assert.Equal(0, mensagem.Tentativas);
    }

    [Fact]
    public void Criar_DadosValidos_FicaDisponivelParaProcessarNaHora()
    {
        var mensagem = MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", Payload, Agora);

        Assert.Equal(Agora, mensagem.ProximoProcessamentoEm);
        Assert.Equal(Agora, mensagem.CriadaEm);
        Assert.Equal(Agora, mensagem.AtualizadaEm);
    }

    [Fact]
    public void Criar_HorarioComFusoDePalmas_GuardaEmUtc()
    {
        var agoraEmPalmas = new DateTimeOffset(2026, 12, 8, 11, 30, 0, TimeSpan.FromHours(-3));

        var mensagem = MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", Payload, agoraEmPalmas);

        Assert.Equal(TimeSpan.Zero, mensagem.CriadaEm.Offset);
        Assert.Equal(Agora, mensagem.CriadaEm);
    }

    [Fact]
    public void Criar_DuasMensagens_GeraIdsDiferentesEmOrdemDeCriacao()
    {
        var primeira = MensagemEntrada.Criar(ClinicaId, "wamid.ficticio-0001", "5563999990001", Payload, Agora);
        var segunda = MensagemEntrada.Criar(ClinicaId, "wamid.ficticio-0002", "5563999990001", Payload, Agora.AddSeconds(1));

        Assert.NotEqual(primeira.Id, segunda.Id);
        Assert.True(primeira.Id.CompareTo(segunda.Id) < 0);
    }

    [Fact]
    public void Criar_ClinicaVazia_LancaArgumentException()
    {
        var excecao = Assert.Throws<ArgumentException>(() => MensagemEntrada.Criar(Guid.Empty, Wamid, "5563999990001", Payload, Agora));

        Assert.Equal("clinicaId", excecao.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_WamidVazio_LancaArgumentException(string wamid)
    {
        Assert.ThrowsAny<ArgumentException>(() => MensagemEntrada.Criar(ClinicaId, wamid, "5563999990001", Payload, Agora));
    }

    [Fact]
    public void Criar_WamidAcimaDoTamanhoMaximo_LancaArgumentOutOfRangeException()
    {
        var wamid = new string('a', MensagemEntrada.TamanhoMaximoWamid + 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => MensagemEntrada.Criar(ClinicaId, wamid, "5563999990001", Payload, Agora));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Criar_PayloadVazio_LancaArgumentException(string payload)
    {
        Assert.ThrowsAny<ArgumentException>(() => MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", payload, Agora));
    }

    [Fact]
    public void Criar_ComEsperaParaAgrupar_SoFicaProntaDepoisDaEspera()
    {
        var mensagem = MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", Payload, Agora, TimeSpan.FromSeconds(4));

        Assert.Equal("5563999990001", mensagem.Remetente);
        Assert.Equal(Agora, mensagem.CriadaEm);
        Assert.Equal(Agora.AddSeconds(4), mensagem.ProximoProcessamentoEm);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("556399999000100000001")]
    public void Criar_RemetenteVazioOuLongoDemais_LancaArgumentException(string remetente)
    {
        Assert.ThrowsAny<ArgumentException>(() => MensagemEntrada.Criar(ClinicaId, Wamid, remetente, Payload, Agora));
    }

    [Fact]
    public void Criar_EsperaNegativa_LancaArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MensagemEntrada.Criar(ClinicaId, Wamid, "5563999990001", Payload, Agora, TimeSpan.FromSeconds(-1)));
    }
}
