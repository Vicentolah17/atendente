using Atendente.Application;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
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
        var servicos = await CriarServicos();

        await Executar(servicos, Texto("Quero marcar uma consulta"));

        var enviada = Assert.Single(_whatsApp.Enviadas);
        Assert.Equal("5563900000001", enviada.Destinatario);
        Assert.Equal("Quero marcar uma consulta", enviada.Texto);
    }

    [Fact]
    public async Task ExecutarAsync_MensagemDeTexto_RegistraAMensagemEnviadaComoAceita()
    {
        var servicos = await CriarServicos();

        await Executar(servicos, Texto("Oi"));

        var registrada = Assert.Single(await Mensagens(servicos));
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
        var servicos = await CriarServicos();

        await Executar(servicos, new MensagemRecebida("wamid.ficticio-0001", "123456789012345", "5563900000001", tipo, Texto: null));

        Assert.Empty(_whatsApp.Enviadas);
        Assert.Empty(await Mensagens(servicos));
    }

    [Fact]
    public async Task ExecutarAsync_EnvioFalha_DeixaAExcecaoSubirSemRegistrar()
    {
        var servicos = await CriarServicos();
        _whatsApp.FalharCom = new FalhaNoEnvioException("A Cloud API não respondeu dentro do tempo limite.");

        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Executar(servicos, Texto("Oi")));

        Assert.Empty(await Mensagens(servicos));
    }

    private async Task<ServiceProvider> CriarServicos()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<IWhatsAppGateway>(_whatsApp);
        });

        return fila.Servicos;
    }

    private static async Task Executar(ServiceProvider servicos, MensagemRecebida mensagem)
    {
        await using var escopo = servicos.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<IProcessarMensagemRecebida>()
            .ExecutarAsync(mensagem, TestContext.Current.CancellationToken);
    }

    private static async Task<List<Mensagem>> Mensagens(ServiceProvider servicos)
    {
        await using var escopo = servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private static MensagemRecebida Texto(string texto) =>
        new("wamid.ficticio-0001", "123456789012345", "5563900000001", "text", texto);
}
