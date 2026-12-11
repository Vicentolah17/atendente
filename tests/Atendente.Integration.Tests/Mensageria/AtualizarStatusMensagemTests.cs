using Atendente.Application;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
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
        var fila = await CriarFila();
        var wamid = await RegistrarEnviada(fila);

        await Executar(fila, new StatusRecebido(wamid, StatusEntrega.Entregue, Erro: null));

        Assert.Equal(StatusEntrega.Entregue, (await Buscar(fila, wamid)).StatusEntrega);
        Assert.Empty(fila.Alertas.Recebidos);
    }

    [Fact]
    public async Task ExecutarAsync_Falhou_GravaOMotivo()
    {
        var fila = await CriarFila();
        var wamid = await RegistrarEnviada(fila);

        await Executar(fila, new StatusRecebido(wamid, StatusEntrega.Falhou, "131026 Message undeliverable"));

        var mensagem = await Buscar(fila, wamid);
        Assert.Equal(StatusEntrega.Falhou, mensagem.StatusEntrega);
        Assert.Equal("131026 Message undeliverable", mensagem.ErroEntrega);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.FalhaNaEntrega, alerta.Tipo);
        Assert.Equal(fila.ClinicaId, alerta.ClinicaId);
        Assert.Contains(wamid, alerta.Detalhe, StringComparison.Ordinal);
        Assert.Contains("131026 Message undeliverable", alerta.Detalhe, StringComparison.Ordinal);
        Assert.DoesNotContain("Oi", alerta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecutarAsync_WamidDesconhecido_IgnoraSemErro()
    {
        var fila = await CriarFila();

        await Executar(fila, new StatusRecebido("wamid.de-fora-do-sistema", StatusEntrega.Lida, Erro: null));
    }

    [Fact]
    public async Task ExecutarAsync_EntregueELidaAoMesmoTempo_TerminaSempreLida()
    {
        var fila = await CriarFila();
        var wamids = new List<string>();
        for (var i = 0; i < 10; i++)
        {
            wamids.Add(await RegistrarEnviada(fila));
        }

        // Cada mensagem recebe "delivered" e "read" em paralelo, cada um no seu escopo, como dois webhooks.
        await Task.WhenAll(wamids.SelectMany(wamid => new[]
        {
            Task.Run(() => Executar(fila, new StatusRecebido(wamid, StatusEntrega.Entregue, Erro: null))),
            Task.Run(() => Executar(fila, new StatusRecebido(wamid, StatusEntrega.Lida, Erro: null))),
        }));

        foreach (var wamid in wamids)
        {
            Assert.Equal(StatusEntrega.Lida, (await Buscar(fila, wamid)).StatusEntrega);
        }
    }

    private Task<FilaDeTeste> CriarFila() =>
        FilaDeTeste.CriarAsync(postgres, configurar: services => services.AddApplication());

    private static async Task<string> RegistrarEnviada(FilaDeTeste fila)
    {
        var wamid = $"wamid.resposta-{Guid.NewGuid():N}";
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, "Oi", FilaDeTeste.Inicio));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return wamid;
    }

    private static async Task Executar(FilaDeTeste fila, StatusRecebido status)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        await escopo.ServiceProvider.GetRequiredService<IAtualizarStatusMensagem>()
            .ExecutarAsync(status, TestContext.Current.CancellationToken);
    }

    private static async Task<Mensagem> Buscar(FilaDeTeste fila, string wamid)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .SingleAsync(m => m.Wamid == wamid, TestContext.Current.CancellationToken);
    }
}
