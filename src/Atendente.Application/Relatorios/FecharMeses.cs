using Atendente.Application.Persistencia;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Relatorios;

/// <summary>
/// Fecha os meses terminados: conta leads, agendamentos, handoffs e tempo de resposta enquanto os
/// pacientes ainda existem e guarda esses números. Depois disso, apagar um paciente não muda mais o
/// relatório daquele mês. O mês corrente nunca é fechado.
/// </summary>
public sealed class FecharMeses(
    IAppDbContext banco,
    CalculadoraDoMes calculadora,
    TimeProvider relogio,
    ILogger<FecharMeses> logger) : IFecharMeses
{
    public async Task<int> FecharPendentesAsync(CancellationToken cancellationToken)
    {
        var clinica = await banco.CarregarClinicaAtualAsync(cancellationToken);
        var agora = relogio.GetUtcNow();
        var mesAtual = UsoMensal.MesDe(clinica.HorarioLocal(agora));

        // Desde o mês do primeiro registro: a clínica ou o primeiro paciente, o que veio antes.
        var primeiroContato = await banco.Pacientes.MinAsync(p => (DateTimeOffset?)p.PrimeiroContatoEm, cancellationToken);
        var desde = primeiroContato is { } contato && contato < clinica.CriadaEm ? contato : clinica.CriadaEm;
        var mes = UsoMensal.MesDe(clinica.HorarioLocal(desde));

        var fechados = (await banco.FechamentosMensais.Select(f => f.Mes).ToListAsync(cancellationToken)).ToHashSet();
        var novos = 0;
        for (; mes < mesAtual; mes = mes.AddMonths(1))
        {
            if (fechados.Contains(mes))
            {
                continue;
            }

            var movimento = await calculadora.CalcularAsync(clinica.InicioDoDia(mes), clinica.InicioDoDia(mes.AddMonths(1)), cancellationToken);
            banco.FechamentosMensais.Add(FechamentoMensal.Criar(mes, movimento, agora));
            novos++;
        }

        if (novos > 0)
        {
            await banco.SaveChangesAsync(cancellationToken);
            logger.LogInformation("{Quantidade} meses fechados", novos);
        }

        return novos;
    }
}
