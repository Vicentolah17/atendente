using Atendente.Application.Operacao;
using Atendente.Application.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Mensageria;

public interface IAtualizarStatusMensagem
{
    Task ExecutarAsync(StatusRecebido status, CancellationToken cancellationToken);
}

/// <summary>
/// Leva o status avisado pela Meta (enviada, entregue, lida, falhou) até a mensagem enviada.
/// </summary>
public sealed class AtualizarStatusMensagem(
    IAppDbContext contexto,
    TimeProvider relogio,
    IAlertasDoOperador alertas,
    ILogger<AtualizarStatusMensagem> logger) : IAtualizarStatusMensagem
{
    private const int MaximoDeTentativas = 3;

    public async Task ExecutarAsync(StatusRecebido status, CancellationToken cancellationToken)
    {
        var mensagem = await contexto.Mensagens.SingleOrDefaultAsync(m => m.Wamid == status.Wamid, cancellationToken);
        if (mensagem is null)
        {
            // Pode ser de uma mensagem mandada por fora do sistema, ou um "sent" que chegou
            // antes de terminarmos de gravar o envio. Os próximos status da mesma mensagem a encontram.
            logger.LogInformation("Status {Status} da mensagem {Wamid} ignorado: mensagem não encontrada", status.Status, status.Wamid);
            return;
        }

        for (var tentativa = 1; ; tentativa++)
        {
            if (!mensagem.AtualizarStatusEntrega(status.Status, relogio.GetUtcNow(), status.Erro))
            {
                return;
            }

            try
            {
                await contexto.SaveChangesAsync(cancellationToken);
                break;
            }
            catch (DbUpdateConcurrencyException conflito) when (tentativa < MaximoDeTentativas)
            {
                // Outro webhook da mesma mensagem ("delivered" e "read" juntos) gravou primeiro.
                // Relê a mensagem e decide de novo, para o status nunca andar para trás.
                foreach (var entrada in conflito.Entries)
                {
                    await entrada.ReloadAsync(cancellationToken);
                }
            }
        }

        logger.LogInformation("Mensagem {Wamid} agora está {Status}", status.Wamid, mensagem.StatusEntrega);

        if (mensagem.StatusEntrega == Domain.Mensageria.StatusEntrega.Falhou)
        {
            alertas.Alertar(new Alerta(
                TipoDeAlerta.FalhaNaEntrega,
                mensagem.ClinicaId,
                $"A Meta não entregou a mensagem {status.Wamid}: {mensagem.ErroEntrega ?? "sem detalhe"}"));
        }
    }
}
