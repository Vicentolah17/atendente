using Atendente.Application.Mensageria;
using Atendente.Application.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;

namespace Atendente.Application.Tests.Mensageria;

public class ProcessarMensagemRecebidaTests
{
    private readonly WhatsAppFalso _whatsApp = new();

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_DevolveOMesmoTextoParaQuemMandou()
    {
        await CasoDeUso().ExecutarAsync(Texto("Quero marcar uma consulta"), TestContext.Current.CancellationToken);

        var enviada = Assert.Single(_whatsApp.Enviadas);
        Assert.Equal("5563900000001", enviada.Destinatario);
        Assert.Equal("Quero marcar uma consulta", enviada.Texto);
    }

    [Theory]
    [InlineData("audio")]
    [InlineData("image")]
    [InlineData("sticker")]
    public async Task ExecutarAsync_MensagemSemTexto_NaoEnviaNada(string tipo)
    {
        var mensagem = new MensagemRecebida("wamid.ficticio-0001", "123456789012345", "5563900000001", tipo, Texto: null);

        await CasoDeUso().ExecutarAsync(mensagem, TestContext.Current.CancellationToken);

        Assert.Empty(_whatsApp.Enviadas);
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalha_DeixaAExcecaoSubirParaOWorkerTentarDeNovo()
    {
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(
            () => CasoDeUso().ExecutarAsync(Texto("Oi"), TestContext.Current.CancellationToken));
    }

    private ProcessarMensagemRecebida CasoDeUso() =>
        new(_whatsApp, NullLogger<ProcessarMensagemRecebida>.Instance);

    private static MensagemRecebida Texto(string texto) =>
        new("wamid.ficticio-0001", "123456789012345", "5563900000001", "text", texto);

    private sealed class WhatsAppFalso : IWhatsAppGateway
    {
        public List<(string Destinatario, string Texto)> Enviadas { get; } = [];

        public Exception? FalharCom { get; set; }

        public Task<string> EnviarTextoAsync(string destinatario, string texto, CancellationToken cancellationToken)
        {
            if (FalharCom is not null)
            {
                throw FalharCom;
            }

            Enviadas.Add((destinatario, texto));
            return Task.FromResult($"wamid.resposta-{Enviadas.Count:0000}");
        }
    }
}
