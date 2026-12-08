using Atendente.Application;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

[Collection(ApiCollection.Nome)]
public class AtualizarStatusMensagemTests(ApiComPostgresFactory postgres)
{
    [Fact]
    public async Task ExecutarAsync_StatusDeMensagemEnviada_AtualizaNoBanco()
    {
        var servicos = await CriarServicos();
        var wamid = await RegistrarEnviada(servicos);

        await Executar(servicos, new StatusRecebido(wamid, StatusEntrega.Entregue, Erro: null));

        Assert.Equal(StatusEntrega.Entregue, (await Buscar(servicos, wamid)).StatusEntrega);
    }

    [Fact]
    public async Task ExecutarAsync_Falhou_GravaOMotivo()
    {
        var servicos = await CriarServicos();
        var wamid = await RegistrarEnviada(servicos);

        await Executar(servicos, new StatusRecebido(wamid, StatusEntrega.Falhou, "131026 Message undeliverable"));

        var mensagem = await Buscar(servicos, wamid);
        Assert.Equal(StatusEntrega.Falhou, mensagem.StatusEntrega);
        Assert.Equal("131026 Message undeliverable", mensagem.ErroEntrega);
    }

    [Fact]
    public async Task ExecutarAsync_WamidDesconhecido_IgnoraSemErro()
    {
        var servicos = await CriarServicos();

        await Executar(servicos, new StatusRecebido("wamid.de-fora-do-sistema", StatusEntrega.Lida, Erro: null));
    }

    [Fact]
    public async Task ExecutarAsync_EntregueELidaAoMesmoTempo_TerminaSempreLida()
    {
        var servicos = await CriarServicos();
        var wamids = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            wamids.Add(await RegistrarEnviada(servicos));
        }

        // Cada mensagem recebe "delivered" e "read" em paralelo, cada um no seu escopo, como dois webhooks.
        await Task.WhenAll(wamids.SelectMany(wamid => new[]
        {
            Task.Run(() => Executar(servicos, new StatusRecebido(wamid, StatusEntrega.Entregue, Erro: null))),
            Task.Run(() => Executar(servicos, new StatusRecebido(wamid, StatusEntrega.Lida, Erro: null))),
        }));

        foreach (var wamid in wamids)
        {
            Assert.Equal(StatusEntrega.Lida, (await Buscar(servicos, wamid)).StatusEntrega);
        }
    }

    private async Task<ServiceProvider> CriarServicos() =>
        (await FilaDeTeste.CriarAsync(postgres, configurar: services => services.AddApplication())).Servicos;

    private static async Task<string> RegistrarEnviada(ServiceProvider servicos)
    {
        var wamid = $"wamid.resposta-{Guid.NewGuid():N}";
        await using var escopo = servicos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, "Oi", FilaDeTeste.Inicio));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return wamid;
    }

    private static async Task Executar(ServiceProvider servicos, StatusRecebido status)
    {
        await using var escopo = servicos.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<IAtualizarStatusMensagem>()
            .ExecutarAsync(status, TestContext.Current.CancellationToken);
    }

    private static async Task<Mensagem> Buscar(ServiceProvider servicos, string wamid)
    {
        await using var escopo = servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .SingleAsync(m => m.Wamid == wamid, TestContext.Current.CancellationToken);
    }
}
