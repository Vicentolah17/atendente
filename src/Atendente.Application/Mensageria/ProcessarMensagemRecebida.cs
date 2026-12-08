using Microsoft.Extensions.Logging;

namespace Atendente.Application.Mensageria;

/// <summary>
/// Por enquanto só registra que a mensagem passou pela fila.
/// A resposta ao paciente entra aqui nos próximos passos: eco, e depois a IA.
/// </summary>
public sealed class ProcessarMensagemRecebida(ILogger<ProcessarMensagemRecebida> logger) : IProcessarMensagemRecebida
{
    public Task ExecutarAsync(MensagemRecebida mensagem, CancellationToken cancellationToken)
    {
        logger.LogInformation("Mensagem {Wamid} do tipo {Tipo} processada", mensagem.Wamid, mensagem.Tipo);
        return Task.CompletedTask;
    }
}
