using Atendente.Application.Mensageria;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Mensageria;

/// <summary>
/// Pega uma mensagem da fila, entrega ao caso de uso e grava o resultado.
/// Cada mensagem tem o próprio escopo de injeção de dependência: DbContext novo e,
/// na Fase 2, o tenant (clínica) definido só para ela.
/// </summary>
public sealed class ProcessadorDaFila(
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    IOptions<FilaOptions> opcoes,
    ILogger<ProcessadorDaFila> logger)
{
    /// <summary>
    /// Processa no máximo uma mensagem. Devolve false quando a fila não tinha nada pronto.
    /// </summary>
    public async Task<bool> ProcessarProximaAsync(CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var fila = escopo.ServiceProvider.GetRequiredService<FilaDeEntrada>();
        var configuracao = opcoes.Value;

        var mensagem = await fila.ReservarProximaAsync(
            relogio.GetUtcNow(), configuracao.TempoLimiteDeProcessamento, cancellationToken);
        if (mensagem is null)
        {
            return false;
        }

        using var _ = logger.BeginScope(new Dictionary<string, object> { ["Wamid"] = mensagem.Wamid });

        try
        {
            var recebida = NotificacaoWebhook.LerMensagem(mensagem.PayloadBruto);
            var casoDeUso = escopo.ServiceProvider.GetRequiredService<IProcessarMensagemRecebida>();
            await casoDeUso.ExecutarAsync(recebida, cancellationToken);

            mensagem.ConcluirProcessamento(relogio.GetUtcNow());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A aplicação está parando. A mensagem fica reservada e volta à fila quando o tempo limite vencer.
            throw;
        }
        catch (Exception ex)
        {
            var politica = new PoliticaDeTentativas(configuracao.MaximoDeTentativas, configuracao.EsperaInicial);
            mensagem.RegistrarFalha(relogio.GetUtcNow(), $"{ex.GetType().Name}: {ex.Message}", politica);

            if (mensagem.Status == StatusMensagemEntrada.Falhou)
            {
                logger.LogError(ex, "Mensagem {Wamid} falhou {Tentativas} vezes e saiu da fila", mensagem.Wamid, mensagem.Tentativas);
            }
            else
            {
                logger.LogWarning(
                    ex,
                    "Tentativa {Tentativa} da mensagem {Wamid} falhou. Nova tentativa em {ProximoProcessamentoEm}",
                    mensagem.Tentativas, mensagem.Wamid, mensagem.ProximoProcessamentoEm);
            }
        }

        // CancellationToken.None: o resultado do processamento precisa ser gravado mesmo durante o desligamento.
        await fila.SalvarAsync(CancellationToken.None);
        return true;
    }
}
