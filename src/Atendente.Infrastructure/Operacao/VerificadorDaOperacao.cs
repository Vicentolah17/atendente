using Atendente.Application.Operacao;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Operacao;

/// <summary>
/// Confere se as filas andam: mensagens de pacientes e avisos à recepção que deviam ter sido
/// processados há mais de <see cref="AlertasOptions.FilaTravadaDepoisDe"/> viram alerta.
/// </summary>
/// <remarks>
/// Roda no mesmo processo dos workers: pega worker travado, não a plataforma fora do ar.
/// Para isso serve o monitoramento externo do /health.
/// </remarks>
public sealed class VerificadorDaOperacao(
    IServiceScopeFactory escopos,
    IAlertasDoOperador alertas,
    TimeProvider relogio,
    IOptions<AlertasOptions> opcoes)
{
    public async Task VerificarAsync(CancellationToken cancellationToken)
    {
        await using var escopo = escopos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var limite = relogio.GetUtcNow() - opcoes.Value.FilaTravadaDepoisDe;

        // SQL direto: olha todas as clínicas de uma vez, sem tenant no escopo.
        var mensagens = await contexto.Database
            .SqlQuery<Atraso>(
                $"""
                SELECT clinica_id, count(*)::int AS quantidade, min(proximo_processamento_em) AS desde
                FROM mensagens_entrada
                WHERE status IN ({nameof(StatusMensagemEntrada.Pendente)}, {nameof(StatusMensagemEntrada.Processando)})
                  AND proximo_processamento_em < {limite}
                GROUP BY clinica_id
                """)
            .ToListAsync(cancellationToken);
        foreach (var atraso in mensagens)
        {
            alertas.Alertar(new Alerta(
                TipoDeAlerta.FilaTravada,
                atraso.ClinicaId,
                $"{atraso.Quantidade} mensagem(ns) de pacientes esperando desde {Formatar(atraso.Desde)} UTC.")
            {
                Agrupador = "mensagens",
            });
        }

        var avisos = await contexto.Database
            .SqlQuery<Atraso>(
                $"""
                SELECT clinica_id, count(*)::int AS quantidade, min(proximo_aviso_a_recepcao_em) AS desde
                FROM handoffs
                WHERE aviso_a_recepcao = {nameof(SituacaoAvisoRecepcao.Pendente)}
                  AND proximo_aviso_a_recepcao_em < {limite}
                GROUP BY clinica_id
                """)
            .ToListAsync(cancellationToken);
        foreach (var atraso in avisos)
        {
            alertas.Alertar(new Alerta(
                TipoDeAlerta.FilaTravada,
                atraso.ClinicaId,
                $"{atraso.Quantidade} aviso(s) de handoff à recepção esperando desde {Formatar(atraso.Desde)} UTC.")
            {
                Agrupador = "avisos-da-recepcao",
            });
        }
    }

    private static string Formatar(DateTimeOffset instante) =>
        instante.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private sealed record Atraso(Guid ClinicaId, int Quantidade, DateTimeOffset Desde);
}
