using Atendente.Application.Persistencia;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Relatorios;

/// <summary>
/// Monta o relatório do mês a partir do que já está gravado: o uso mensal (conversas, mensagens
/// por categoria e IA) e os registros do mês (pacientes, solicitações, handoffs e mensagens).
/// Nada é guardado: o relatório é calculado a cada pedido.
/// </summary>
public sealed class GerarRelatorioMensal(IAppDbContext banco) : IGerarRelatorioMensal
{
    public const int PrimeiroAno = 2000;
    public const int UltimoAno = 9999;

    public async Task<RelatorioMensal> ExecutarAsync(int ano, int mes, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ano, PrimeiroAno);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ano, UltimoAno);
        ArgumentOutOfRangeException.ThrowIfLessThan(mes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mes, 12);

        // Todas as consultas passam pelo filtro de clínica: só entram dados da clínica do escopo.
        var clinica = await banco.CarregarClinicaAtualAsync(cancellationToken);
        var primeiroDia = new DateOnly(ano, mes, 1);
        var inicio = clinica.InicioDoDia(primeiroDia);
        var fim = clinica.InicioDoDia(primeiroDia.AddMonths(1));

        var uso = await banco.UsosMensais.AsNoTracking().SingleOrDefaultAsync(u => u.Mes == primeiroDia, cancellationToken);

        return new RelatorioMensal(
            clinica.Id,
            clinica.Nome,
            primeiroDia,
            clinica.FusoHorario,
            inicio,
            fim,
            uso?.Conversas ?? 0,
            await LeadsAsync(inicio, fim, cancellationToken),
            await AgendamentosAsync(inicio, fim, cancellationToken),
            await HandoffsAsync(inicio, fim, cancellationToken),
            await TempoDeRespostaAsync(inicio, fim, cancellationToken),
            Mensagens(uso),
            Ia(uso));
    }

    private async Task<LeadsDoMes> LeadsAsync(DateTimeOffset inicio, DateTimeOffset fim, CancellationToken cancellationToken)
    {
        var etapas = await banco.Pacientes
            .Where(p => p.PrimeiroContatoEm >= inicio && p.PrimeiroContatoEm < fim)
            .GroupBy(p => p.EtapaNoFunil)
            .Select(g => new { Etapa = g.Key, Quantidade = g.Count() })
            .ToListAsync(cancellationToken);

        return new LeadsDoMes(
            etapas.Sum(e => e.Quantidade),
            etapas.Where(e => e.Etapa != EtapaFunil.Novo).Sum(e => e.Quantidade));
    }

    private async Task<AgendamentosDoMes> AgendamentosAsync(DateTimeOffset inicio, DateTimeOffset fim, CancellationToken cancellationToken)
    {
        var porStatus = await banco.SolicitacoesAgendamento
            .Where(s => s.CriadaEm >= inicio && s.CriadaEm < fim)
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Quantidade = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Quantidade, cancellationToken);

        return new AgendamentosDoMes(
            porStatus.Values.Sum(),
            porStatus.GetValueOrDefault(StatusSolicitacao.Pendente),
            porStatus.GetValueOrDefault(StatusSolicitacao.Confirmada),
            porStatus.GetValueOrDefault(StatusSolicitacao.Cancelada));
    }

    private async Task<HandoffsDoMes> HandoffsAsync(DateTimeOffset inicio, DateTimeOffset fim, CancellationToken cancellationToken)
    {
        var handoffs = await banco.Handoffs
            .Where(h => h.CriadoEm >= inicio && h.CriadoEm < fim)
            .GroupBy(h => new { h.Origem, h.ResolvidoPor })
            .Select(g => new { g.Key.Origem, g.Key.ResolvidoPor, Quantidade = g.Count() })
            .ToListAsync(cancellationToken);

        return new HandoffsDoMes(
            handoffs.Sum(h => h.Quantidade),
            handoffs.Where(h => h.Origem == OrigemHandoff.Agente).Sum(h => h.Quantidade),
            handoffs.Where(h => h.Origem == OrigemHandoff.FalhaNoAtendimento).Sum(h => h.Quantidade),
            handoffs.Where(h => h.ResolvidoPor == MotivoTransicao.TempoLimiteDoHandoff).Sum(h => h.Quantidade));
    }

    private async Task<TempoDeRespostaDoMes> TempoDeRespostaAsync(DateTimeOffset inicio, DateTimeOffset fim, CancellationToken cancellationToken)
    {
        // Um dia antes do início: a resposta enviada logo no começo do mês pode ser a uma mensagem do mês anterior.
        var desde = inicio - Conversa.DuracaoDaJanela;
        var mensagens = await banco.Mensagens
            .AsNoTracking()
            .Where(m => m.ConversaId != null && m.CriadaEm >= desde && m.CriadaEm < fim)
            .OrderBy(m => m.CriadaEm)
            .ThenBy(m => m.Id)
            .Select(m => new MensagemNoTempo(m.ConversaId!.Value, m.Direcao, m.CriadaEm))
            .ToListAsync(cancellationToken);

        var tempo = TempoDeResposta.Calcular(mensagens, inicio, fim);
        return new TempoDeRespostaDoMes(tempo.Respostas, tempo.Media is { } media ? Math.Round(media.TotalSeconds, 1) : null);
    }

    private static MensagensDoMes Mensagens(UsoMensal? uso) => uso is null
        ? new MensagensDoMes(0, 0, 0, 0, 0)
        : new MensagensDoMes(uso.MensagensRecebidas, uso.MensagensServico, uso.MensagensUtilidade, uso.MensagensMarketing, uso.MensagensEnviadas);

    private static IaDoMes Ia(UsoMensal? uso) => uso is null
        ? new IaDoMes(0, 0, 0, 0, 0m)
        : new IaDoMes(uso.TokensEntrada, uso.TokensSaida, uso.TokensCacheLeitura, uso.TokensCacheEscrita, uso.CustoEstimadoIaUsd);
}
