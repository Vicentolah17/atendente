using Atendente.Application.Privacidade;
using Atendente.Application.Tenancy;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Privacidade;

/// <summary>
/// Procura, em todas as clínicas, pacientes que passaram do prazo de retenção da clínica deles e
/// apaga cada um no escopo da clínica dele.
/// </summary>
public sealed class VerificadorDeRetencao(
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    IOptions<RetencaoOptions> opcoes,
    ILogger<VerificadorDeRetencao> logger)
{
    /// <summary>Verifica um lote. Devolve quantos pacientes foram apagados.</summary>
    public async Task<int> VerificarLoteAsync(CancellationToken cancellationToken)
    {
        var vencidos = await BuscarVencidosAsync(cancellationToken);

        var apagados = 0;
        foreach (var paciente in vencidos)
        {
            await using var escopo = escopos.CreateAsyncScope();
            escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(paciente.ClinicaId);

            try
            {
                if (await escopo.ServiceProvider.GetRequiredService<IExcluirDadosDoPaciente>()
                    .ExecutarAsync(paciente.Id, MotivoDaExclusao.Retencao, cancellationToken))
                {
                    apagados++;
                }
            }
            catch (DbUpdateConcurrencyException)
            {
                // O paciente escreveu durante a exclusão: a conversa mudou. A próxima volta confere de novo.
                logger.LogInformation("Paciente {PacienteId} mudou durante a retenção", paciente.Id);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Erro ao apagar os dados do paciente {PacienteId} pela retenção", paciente.Id);
            }
        }

        return apagados;
    }

    /// <summary>
    /// Pacientes cuja última mensagem é mais antiga que o prazo da clínica. A última mensagem é o
    /// fim da janela da conversa menos as 24 horas; sem conversa, vale o primeiro contato.
    /// </summary>
    /// <remarks>SQL direto porque lê pacientes de todas as clínicas, antes de existir um tenant no escopo.</remarks>
    private async Task<List<PacienteVencido>> BuscarVencidosAsync(CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = relogio.GetUtcNow();
        var janela = Conversa.DuracaoDaJanela;

        return await contexto.Database
            .SqlQuery<PacienteVencido>(
                $"""
                SELECT p.id, p.clinica_id
                FROM pacientes p
                JOIN clinicas c ON c.id = p.clinica_id
                LEFT JOIN conversas cv ON cv.paciente_id = p.id
                WHERE COALESCE(cv.janela_aberta_ate - {janela}, cv.iniciada_em, p.primeiro_contato_em)
                      < {agora} - make_interval(months => c.retencao_em_meses)
                ORDER BY p.id
                LIMIT {opcoes.Value.TamanhoDoLote}
                """)
            .ToListAsync(cancellationToken);
    }

    private sealed record PacienteVencido(Guid Id, Guid ClinicaId);
}
