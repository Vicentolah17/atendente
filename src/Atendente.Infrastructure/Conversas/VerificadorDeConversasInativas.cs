using Atendente.Application.Conversas;
using Atendente.Application.Tenancy;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Conversas;

/// <summary>
/// Procura, em todas as clínicas, conversas com prazo vencido e aplica os prazos de cada uma no
/// escopo da clínica dela.
/// </summary>
public sealed class VerificadorDeConversasInativas(
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    IOptions<ConversasInativasOptions> opcoes,
    ILogger<VerificadorDeConversasInativas> logger)
{
    /// <summary>Verifica um lote. Devolve quantas conversas mudaram de estado.</summary>
    public async Task<int> VerificarLoteAsync(CancellationToken cancellationToken)
    {
        var configuracao = opcoes.Value;
        var vencidas = await BuscarVencidasAsync(configuracao, cancellationToken);

        var alteradas = 0;
        foreach (var conversa in vencidas)
        {
            await using var escopo = escopos.CreateAsyncScope();
            escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(conversa.ClinicaId);

            try
            {
                var vencido = await escopo.ServiceProvider.GetRequiredService<IAplicarPrazosDaConversa>()
                    .ExecutarAsync(conversa.Id, configuracao.TempoLimiteDoHandoff, cancellationToken);
                if (vencido != PrazoVencido.Nenhum)
                {
                    alteradas++;
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                // O atendimento gravou a conversa ao mesmo tempo. A próxima volta confere de novo.
                logger.LogInformation("Conversa {ConversaId} mudou durante a verificação de prazos", conversa.Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Erro ao aplicar os prazos da conversa {ConversaId}", conversa.Id);
            }
        }

        return alteradas;
    }

    /// <summary>
    /// As conversas abertas cuja janela fechou (24 horas sem mensagem do paciente) e as que estão
    /// com a equipe há mais que o tempo limite.
    /// </summary>
    /// <remarks>
    /// SQL direto porque lê conversas de todas as clínicas, antes de existir um tenant no escopo.
    /// As condições repetem <see cref="Conversa.AplicarPrazos"/>, que confere de novo cada uma.
    /// </remarks>
    private async Task<List<ConversaVencida>> BuscarVencidasAsync(ConversasInativasOptions configuracao, CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = relogio.GetUtcNow();
        var iniciadaAte = agora - Conversa.DuracaoDaJanela;
        var transferidaAte = agora - configuracao.TempoLimiteDoHandoff;

        return await contexto.Database
            .SqlQuery<ConversaVencida>(
                $"""
                SELECT id, clinica_id FROM conversas
                WHERE (estado <> {nameof(EstadoConversa.Encerrada)}
                       AND (janela_aberta_ate <= {agora} OR (janela_aberta_ate IS NULL AND iniciada_em <= {iniciadaAte})))
                   OR (estado = {nameof(EstadoConversa.AguardandoHumano)} AND transferida_para_humano_em <= {transferidaAte})
                ORDER BY id
                LIMIT {configuracao.TamanhoDoLote}
                """)
            .ToListAsync(cancellationToken);
    }

    private sealed record ConversaVencida(Guid Id, Guid ClinicaId);
}
