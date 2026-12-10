using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Recepcao;

/// <summary>
/// Roda junto com a Api: enquanto houver aviso de handoff pronto, envia um atrás do outro;
/// sem nenhum, espera um pouco e olha de novo.
/// </summary>
public sealed class WorkerDeAvisosDaRecepcao(
    ProcessadorDeAvisosDaRecepcao processador,
    TimeProvider relogio,
    IOptions<AvisosDaRecepcaoOptions> opcoes,
    ILogger<WorkerDeAvisosDaRecepcao> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker de avisos da recepção iniciado");

        while (!stoppingToken.IsCancellationRequested)
        {
            bool processouAlgum;
            try
            {
                processouAlgum = await processador.ProcessarProximoAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Banco fora do ar, por exemplo. O worker não pode morrer: tenta de novo na próxima volta.
                logger.LogError(ex, "Erro ao procurar avisos pendentes da recepção");
                processouAlgum = false;
            }

            if (!processouAlgum)
            {
                try
                {
                    await Task.Delay(opcoes.Value.IntervaloDeConsulta, relogio, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        logger.LogInformation("Worker de avisos da recepção parado");
    }
}
