using Atendente.Application.Tenancy;
using Atendente.Application.Uso;
using Atendente.Domain.Uso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Uso;

/// <summary>
/// Soma ao uso do mês com um INSERT ... ON CONFLICT DO UPDATE: o Postgres cria a linha do mês na
/// primeira vez e, nas seguintes, soma em cima do valor gravado. Dois workers somando ao mesmo
/// tempo não perdem parcela, o que aconteceria se cada um lesse, somasse e gravasse.
/// O custo da IA também vai para o gasto do dia, que o limite de gasto diário confere.
/// </summary>
internal sealed class RegistroDeUso(AppDbContext contexto, ITenantContext tenant) : IRegistroDeUso
{
    public async Task SomarAsync(IncrementoDeUso incremento, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(incremento);

        // SQL direto não passa pelo interceptor de clínica: a clínica vem do escopo, e sem ela não grava.
        if (!tenant.EstaDefinido)
        {
            throw new TenantNaoDefinidoException();
        }

        var clinicaId = tenant.ClinicaId;
        var clinica = await contexto.Clinicas.AsNoTracking().SingleAsync(c => c.Id == clinicaId, cancellationToken);
        var horarioLocal = clinica.HorarioLocal(agora);
        var mes = UsoMensal.MesDe(horarioLocal);
        var agoraUtc = agora.ToUniversalTime();
        var id = Guid.CreateVersion7(agoraUtc);

        await contexto.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO usos_mensais
                (id, clinica_id, mes, conversas, mensagens_recebidas, mensagens_servico, mensagens_utilidade,
                 mensagens_marketing, tokens_entrada, tokens_saida, tokens_cache_leitura, tokens_cache_escrita,
                 custo_estimado_ia_usd, criado_em, atualizado_em)
            VALUES
                ({id}, {clinicaId}, {mes}, {incremento.Conversas}, {incremento.MensagensRecebidas},
                 {incremento.MensagensServico}, {incremento.MensagensUtilidade}, {incremento.MensagensMarketing},
                 {incremento.TokensEntrada}, {incremento.TokensSaida}, {incremento.TokensCacheLeitura},
                 {incremento.TokensCacheEscrita}, {incremento.CustoEstimadoIaUsd}, {agoraUtc}, {agoraUtc})
            ON CONFLICT (clinica_id, mes) DO UPDATE SET
                conversas = usos_mensais.conversas + excluded.conversas,
                mensagens_recebidas = usos_mensais.mensagens_recebidas + excluded.mensagens_recebidas,
                mensagens_servico = usos_mensais.mensagens_servico + excluded.mensagens_servico,
                mensagens_utilidade = usos_mensais.mensagens_utilidade + excluded.mensagens_utilidade,
                mensagens_marketing = usos_mensais.mensagens_marketing + excluded.mensagens_marketing,
                tokens_entrada = usos_mensais.tokens_entrada + excluded.tokens_entrada,
                tokens_saida = usos_mensais.tokens_saida + excluded.tokens_saida,
                tokens_cache_leitura = usos_mensais.tokens_cache_leitura + excluded.tokens_cache_leitura,
                tokens_cache_escrita = usos_mensais.tokens_cache_escrita + excluded.tokens_cache_escrita,
                custo_estimado_ia_usd = usos_mensais.custo_estimado_ia_usd + excluded.custo_estimado_ia_usd,
                atualizado_em = GREATEST(usos_mensais.atualizado_em, excluded.atualizado_em)
            """,
            cancellationToken);

        if (incremento.CustoEstimadoIaUsd > 0)
        {
            var dia = GastoDiario.DiaDe(horarioLocal);
            await contexto.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO gastos_diarios (id, clinica_id, dia, custo_estimado_ia_usd, criado_em, atualizado_em)
                VALUES ({Guid.CreateVersion7(agoraUtc)}, {clinicaId}, {dia}, {incremento.CustoEstimadoIaUsd}, {agoraUtc}, {agoraUtc})
                ON CONFLICT (clinica_id, dia) DO UPDATE SET
                    custo_estimado_ia_usd = gastos_diarios.custo_estimado_ia_usd + excluded.custo_estimado_ia_usd,
                    atualizado_em = GREATEST(gastos_diarios.atualizado_em, excluded.atualizado_em)
                """,
                cancellationToken);
        }
    }
}
