using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Mensageria;

/// <summary>
/// Roda junto com a Api, consumindo a fila de entrada: enquanto houver mensagem pronta, processa
/// uma atrás da outra; com a fila vazia, espera um pouco e olha de novo.
/// </summary>
public sealed class WorkerDaFila(
    ProcessadorDaFila processador,
    TimeProvider relogio,
    IOptions<FilaOptions> opcoes,
    ILogger<WorkerDaFila> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker da fila iniciado");

        while (!stoppingToken.IsCancellationRequested)
        {
            bool processouAlguma;
            try
            {
                processouAlguma = await processador.ProcessarProximaAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Erro fora do processamento da mensagem, como o banco fora do ar. O worker não pode morrer:
                // registra e tenta de novo na próxima volta.
                logger.LogError(ex, "Erro ao consultar a fila de entrada");
                processouAlguma = false;
            }

            if (!processouAlguma)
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

        logger.LogInformation("Worker da fila parado");
    }
}
