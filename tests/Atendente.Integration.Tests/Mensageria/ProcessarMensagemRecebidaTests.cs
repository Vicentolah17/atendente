using Atendente.Application;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

// O caso de uso grava no banco, então roda contra um Postgres de verdade (banco vazio por teste).
[Collection(ApiCollection.Nome)]
public class ProcessarMensagemRecebidaTests(ApiComPostgresFactory postgres)
{
    private readonly WhatsAppFalso _whatsApp = new();

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_DevolveOMesmoTextoParaQuemMandou()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Quero marcar uma consulta"));

        var enviada = Assert.Single(_whatsApp.Enviadas);
        Assert.Equal("5563900000001", enviada.Destinatario);
        Assert.Equal("Quero marcar uma consulta", enviada.Texto);
    }

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_RespondePeloNumeroDaClinicaQueRecebeu()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi"));

        Assert.Equal(WhatsApp.WebhookDeTeste.PhoneNumberId, Assert.Single(_whatsApp.Enviadas).PhoneNumberId);
    }

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_RegistraAMensagemNaClinicaDoEscopo()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi"));

        Assert.Equal(fila.ClinicaId, Assert.Single(await Mensagens(fila)).ClinicaId);
    }

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_RegistraAMensagemEnviadaComoAceita()
    {
        var fila = await CriarFila();

        await Executar(fila, Texto("Oi"));

        var registrada = Assert.Single(await Mensagens(fila));
        Assert.Equal(_whatsApp.Enviadas.Single().Wamid, registrada.Wamid);
        Assert.Equal(DirecaoMensagem.Saida, registrada.Direcao);
        Assert.Equal("Oi", registrada.Conteudo);
        Assert.Equal(StatusEntrega.Aceita, registrada.StatusEntrega);
        Assert.Equal(FilaDeTeste.Inicio, registrada.CriadaEm);
    }

    [Theory]
    [InlineData("audio")]
    [InlineData("image")]
    [InlineData("sticker")]
    public async Task ExecutarAsync_MensagemSemTexto_NaoEnviaNemRegistra(string tipo)
    {
        var fila = await CriarFila();

        await Executar(fila, new MensagemRecebida("wamid.ficticio-0001", "123456789012345", "5563900000001", tipo, Texto: null));

        Assert.Empty(_whatsApp.Enviadas);
        Assert.Empty(await Mensagens(fila));
    }

    [Fact]
    public async Task ExecutarAsync_GrupoDeMensagens_RespondeUmaVezComOsTextosNaOrdem()
    {
        var fila = await CriarFila();
        var audio = new MensagemRecebida("wamid.ficticio-0002", "123456789012345", "5563900000001", "audio", Texto: null);

        await Executar(fila, Texto("Oi"), audio, Texto("quanto custa a limpeza de pele?"));

        Assert.Equal("Oi\nquanto custa a limpeza de pele?", Assert.Single(_whatsApp.Enviadas).Texto);
        Assert.Single(await Mensagens(fila));
    }

    [Fact]
    public async Task ExecutarAsync_GrupoRespondido_ContaRecebidasEUmaRespostaDeServicoNoMes()
    {
        var fila = await CriarFila();
        var audio = new MensagemRecebida("wamid.ficticio-0002", "123456789012345", "5563900000001", "audio", Texto: null);

        await Executar(fila, Texto("Oi"), audio);

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal(2, uso.MensagensRecebidas);
        Assert.Equal(1, uso.MensagensServico);
        Assert.Equal(0, uso.TotalDeTokens);
    }

    [Fact]
    public async Task ExecutarAsync_SoMidia_ContaAsRecebidasSemResposta()
    {
        var fila = await CriarFila();

        await Executar(fila, new MensagemRecebida("wamid.ficticio-0001", "123456789012345", "5563900000001", "image", Texto: null));

        var uso = Assert.Single(await Usos(fila));
        Assert.Equal((1, 0), (uso.MensagensRecebidas, uso.MensagensEnviadas));
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalha_NaoContaUso()
    {
        var fila = await CriarFila();
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(fila, Texto("Oi")));

        Assert.Empty(await Usos(fila));
    }

    [Fact]
    public async Task ExecutarAsync_GrupoDeRemetentesDiferentes_LancaArgumentException()
    {
        var fila = await CriarFila();
        var deOutro = new MensagemRecebida("wamid.ficticio-0002", "123456789012345", "5563900000002", "text", "Oi");

        await Assert.ThrowsAsync<ArgumentException>(() => Executar(fila, Texto("Oi"), deOutro));
        Assert.Empty(_whatsApp.Enviadas);
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalha_DeixaAExcecaoSubirSemRegistrar()
    {
        var fila = await CriarFila();
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(fila, Texto("Oi")));

        Assert.Empty(await Mensagens(fila));
    }

    private async Task<FilaDeTeste> CriarFila()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<IWhatsAppGateway>(_whatsApp);
        });

        return fila;
    }

    private static async Task Executar(FilaDeTeste fila, params MensagemRecebida[] mensagens)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        await escopo.ServiceProvider.GetRequiredService<IProcessarMensagemRecebida>()
            .ExecutarAsync(mensagens, TestContext.Current.CancellationToken);
    }

    private static async Task<List<Mensagem>> Mensagens(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<List<UsoMensal>> Usos(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().UsosMensais
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private static MensagemRecebida Texto(string texto) =>
        new("wamid.ficticio-0001", "123456789012345", "5563900000001", "text", texto);
}
