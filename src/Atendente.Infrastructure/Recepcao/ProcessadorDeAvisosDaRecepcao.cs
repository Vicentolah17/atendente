using Atendente.Application.Recepcao;
using Atendente.Application.Tenancy;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Recepcao;

/// <summary>
/// Pega o próximo aviso pendente de handoff (de qualquer clínica) e entrega ao caso de uso, no
/// escopo da clínica dele. O handoff faz o papel de caixa de saída: é gravado junto com a
/// conversa, e o aviso sai depois, com novas tentativas se a Meta falhar.
/// </summary>
public sealed class ProcessadorDeAvisosDaRecepcao(
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    IOptions<AvisosDaRecepcaoOptions> opcoes,
    ILogger<ProcessadorDeAvisosDaRecepcao> logger)
{
    /// <summary>Processa no máximo um aviso. Devolve false quando não havia nenhum pronto.</summary>
    public async Task<bool> ProcessarProximoAsync(CancellationToken cancellationToken)
    {
        var configuracao = opcoes.Value;
        var reservado = await ReservarProximoAsync(configuracao.TempoLimiteDoEnvio, cancellationToken);
        if (reservado is null)
        {
            return false;
        }

        await using var escopo = escopos.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(reservado.ClinicaId);

        using var _ = logger.BeginScope(new Dictionary<string, object>
        {
            ["HandoffId"] = reservado.Id,
            ["ClinicaId"] = reservado.ClinicaId,
        });

        try
        {
            var politica = new PoliticaDeTentativas(configuracao.MaximoDeTentativas, configuracao.EsperaInicial);
            await escopo.ServiceProvider.GetRequiredService<IAvisarRecepcao>()
                .ExecutarAsync(reservado.Id, politica, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A aplicação está parando: o aviso continua reservado e volta quando o tempo limite vencer.
            throw;
        }
        catch (Exception ex)
        {
            // Falha fora do envio (banco, por exemplo): o aviso volta sozinho quando a reserva vencer.
            logger.LogError(ex, "Erro ao avisar a recepção do handoff {HandoffId}", reservado.Id);
        }

        return true;
    }

    /// <summary>
    /// Reserva o aviso pendente mais antigo empurrando o próximo horário dele para depois do tempo
    /// limite: outro worker não pega o mesmo aviso enquanto este envia.
    /// </summary>
    /// <remarks>
    /// Um UPDATE só, com FOR UPDATE SKIP LOCKED, como na fila de entrada. É SQL direto porque lê
    /// handoffs de todas as clínicas, antes de existir um tenant no escopo.
    /// </remarks>
    private async Task<HandoffReservado?> ReservarProximoAsync(TimeSpan tempoLimite, CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = relogio.GetUtcNow();
        var reservadoAte = agora + tempoLimite;

        var reservados = await contexto.Database
            .SqlQuery<HandoffReservado>(
                $"""
                UPDATE handoffs
                SET proximo_aviso_a_recepcao_em = {reservadoAte}
                WHERE id = (
                    SELECT id FROM handoffs
                    WHERE aviso_a_recepcao = {nameof(SituacaoAvisoRecepcao.Pendente)}
                      AND proximo_aviso_a_recepcao_em <= {agora}
                      AND resolvido_em IS NULL
                    ORDER BY proximo_aviso_a_recepcao_em
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING id, clinica_id
                """)
            .ToListAsync(cancellationToken);

        return reservados.SingleOrDefault();
    }

    private sealed record HandoffReservado(Guid Id, Guid ClinicaId);
}
