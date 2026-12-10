using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Conversas;

/// <summary>
/// Roda junto com a Api: de tempos em tempos encerra as conversas inativas e devolve ao agente as
/// que passaram do tempo limite com a equipe.
/// </summary>
public sealed class WorkerDeConversasInativas(
    VerificadorDeConversasInativas verificador,
    TimeProvider relogio,
    IOptions<ConversasInativasOptions> opcoes,
    ILogger<WorkerDeConversasInativas> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Rotina de conversas inativas iniciada");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Lote com mudanças pode ter deixado outras para trás: olha de novo sem esperar.
                while (await verificador.VerificarLoteAsync(stoppingToken) > 0)
                {
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Banco fora do ar, por exemplo. A rotina não pode morrer: tenta de novo na próxima volta.
                logger.LogError(ex, "Erro ao procurar conversas com prazo vencido");
            }

            try
            {
                await Task.Delay(opcoes.Value.IntervaloDeVerificacao, relogio, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        logger.LogInformation("Rotina de conversas inativas parada");
    }
}
