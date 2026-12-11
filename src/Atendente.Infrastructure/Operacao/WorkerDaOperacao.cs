using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Operacao;

/// <summary>Roda junto com a Api: de tempos em tempos confere se as filas andam.</summary>
public sealed class WorkerDaOperacao(
    VerificadorDaOperacao verificador,
    TimeProvider relogio,
    IOptions<AlertasOptions> opcoes,
    ILogger<WorkerDaOperacao> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(opcoes.Value.IntervaloDeVerificacao, relogio, stoppingToken);
                await verificador.VerificarAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Banco fora do ar, por exemplo: o /health já mostra. A verificação tenta de novo na próxima volta.
                logger.LogError(ex, "Erro ao conferir as filas");
            }
        }
    }
}
