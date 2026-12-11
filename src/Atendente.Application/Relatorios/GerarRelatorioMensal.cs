using Atendente.Application.Persistencia;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Relatorios;

/// <summary>
/// Monta o relatório do mês. Conversas, mensagens por categoria e IA vêm do uso mensal. Leads,
/// agendamentos, handoffs e tempo de resposta vêm do fechamento do mês, quando ele já foi
/// fechado; senão, são contados agora nos registros da clínica.
/// </summary>
public sealed class GerarRelatorioMensal(IAppDbContext banco, CalculadoraDoMes calculadora) : IGerarRelatorioMensal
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
        var fechamento = await banco.FechamentosMensais.AsNoTracking().SingleOrDefaultAsync(f => f.Mes == primeiroDia, cancellationToken);
        var movimento = fechamento?.Movimento ?? await calculadora.CalcularAsync(inicio, fim, cancellationToken);

        return new RelatorioMensal(
            clinica.Id,
            clinica.Nome,
            primeiroDia,
            clinica.FusoHorario,
            inicio,
            fim,
            uso?.Conversas ?? 0,
            movimento.Leads,
            movimento.Agendamentos,
            movimento.Handoffs,
            movimento.TempoDeResposta,
            Mensagens(uso),
            Ia(uso),
            fechamento?.FechadoEm);
    }

    private static MensagensDoMes Mensagens(UsoMensal? uso) => uso is null
        ? new MensagensDoMes(0, 0, 0, 0, 0)
        : new MensagensDoMes(uso.MensagensRecebidas, uso.MensagensServico, uso.MensagensUtilidade, uso.MensagensMarketing, uso.MensagensEnviadas);

    private static IaDoMes Ia(UsoMensal? uso) => uso is null
        ? new IaDoMes(0, 0, 0, 0, 0m)
        : new IaDoMes(uso.TokensEntrada, uso.TokensSaida, uso.TokensCacheLeitura, uso.TokensCacheEscrita, uso.CustoEstimadoIaUsd);
}
