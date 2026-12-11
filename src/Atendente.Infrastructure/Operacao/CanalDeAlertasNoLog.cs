using Microsoft.Extensions.Logging;

namespace Atendente.Infrastructure.Operacao;

/// <summary>Sem o Telegram configurado: o alerta fica só no log, como aviso.</summary>
public sealed class CanalDeAlertasNoLog(ILogger<CanalDeAlertasNoLog> logger) : ICanalDeAlertas
{
    public Task EnviarAsync(string texto, CancellationToken cancellationToken)
    {
        logger.LogWarning("Alerta ao operador (Telegram não configurado): {Texto}", texto);
        return Task.CompletedTask;
    }
}
