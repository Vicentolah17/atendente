using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Privacidade;

/// <summary>Roda junto com a Api: de tempos em tempos apaga os pacientes com o prazo de retenção vencido.</summary>
public sealed class WorkerDeRetencao(
    VerificadorDeRetencao verificador,
    TimeProvider relogio,
    IOptions<RetencaoOptions> opcoes,
    ILogger<WorkerDeRetencao> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Rotina de retenção iniciada");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Lote cheio pode ter deixado outros para trás: olha de novo sem esperar.
                while (await verificador.VerificarLoteAsync(stoppingToken) >= opcoes.Value.TamanhoDoLote)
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
                logger.LogError(ex, "Erro ao procurar pacientes com o prazo de retenção vencido");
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

        logger.LogInformation("Rotina de retenção parada");
    }
}
