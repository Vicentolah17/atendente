using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Atendente.Integration.Tests.Mensageria;

[Collection(ApiCollection.Nome)]
public class WorkerDaFilaTests(ApiComPostgresFactory postgres)
{
    [Fact]
    public async Task ExecuteAsync_MensagemChegaComOWorkerRodando_ProcessaSozinho()
    {
        // Relógio de verdade: aqui o que se testa é o laço do worker, que espera e consulta de novo.
        var fila = await FilaDeTeste.CriarAsync(
            postgres,
            TimeProvider.System,
            new() { ["Fila:IntervaloDeConsulta"] = "00:00:00.100" });
        var worker = fila.Servicos.GetServices<IHostedService>().OfType<WorkerDaFila>().Single();
        await worker.StartAsync(TestContext.Current.CancellationToken);

        var wamid = await fila.EnfileirarAsync(quando: DateTimeOffset.UtcNow);

        var status = StatusMensagemEntrada.Pendente;
        for (var espera = 0; espera < 100 && status != StatusMensagemEntrada.Processada; espera++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            status = (await fila.BuscarAsync(wamid)).Status;
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);
        Assert.Equal(StatusMensagemEntrada.Processada, status);
    }
}
