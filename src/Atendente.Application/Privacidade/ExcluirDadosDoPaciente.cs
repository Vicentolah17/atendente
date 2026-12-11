using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.Relatorios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Privacidade;

/// <summary>
/// Apaga de vez um paciente: cadastro, conversa e as mudanças de estado dela, mensagens,
/// solicitações, handoffs e as mensagens brutas da fila. Fica só o que não identifica ninguém:
/// o uso mensal e os fechamentos dos meses.
/// </summary>
/// <remarks>
/// Antes de apagar, os meses terminados são fechados, para o relatório deles não mudar.
/// A fila é limpa primeiro: se o resto falhar, o paciente continua lá e a exclusão pode ser repetida.
/// </remarks>
public sealed class ExcluirDadosDoPaciente(
    IAppDbContext banco,
    IFecharMeses fecharMeses,
    IFilaDeEntrada fila,
    ILogger<ExcluirDadosDoPaciente> logger) : IExcluirDadosDoPaciente
{
    public async Task<bool> ExecutarAsync(Guid pacienteId, MotivoDaExclusao motivo, CancellationToken cancellationToken)
    {
        var paciente = await banco.Pacientes.SingleOrDefaultAsync(p => p.Id == pacienteId, cancellationToken);
        if (paciente is null)
        {
            return false;
        }

        await fecharMeses.FecharPendentesAsync(cancellationToken);
        var daFila = await fila.ApagarTerminadasDoRemetenteAsync(paciente.Telefone, cancellationToken);

        var conversaIds = await banco.Conversas.Where(c => c.PacienteId == pacienteId).Select(c => c.Id).ToListAsync(cancellationToken);
        var mensagens = await banco.Mensagens.Where(m => m.ConversaId != null && conversaIds.Contains(m.ConversaId.Value)).ToListAsync(cancellationToken);

        banco.Mensagens.RemoveRange(mensagens);
        banco.SolicitacoesAgendamento.RemoveRange(
            await banco.SolicitacoesAgendamento.Where(s => s.PacienteId == pacienteId).ToListAsync(cancellationToken));
        banco.Handoffs.RemoveRange(await banco.Handoffs.Where(h => h.PacienteId == pacienteId).ToListAsync(cancellationToken));
        banco.TransicoesConversa.RemoveRange(
            await banco.TransicoesConversa.Where(t => conversaIds.Contains(t.ConversaId)).ToListAsync(cancellationToken));
        banco.Conversas.RemoveRange(await banco.Conversas.Where(c => c.PacienteId == pacienteId).ToListAsync(cancellationToken));
        banco.Pacientes.Remove(paciente);

        // Uma gravação só: o EF Core apaga na ordem das chaves estrangeiras, numa transação.
        await banco.SaveChangesAsync(cancellationToken);

        // Só ids e quantidades: o log não guarda o telefone que acabou de ser apagado.
        logger.LogInformation(
            "Dados do paciente {PacienteId} apagados ({Motivo}): {Mensagens} mensagens e {DaFila} mensagens da fila",
            pacienteId,
            motivo,
            mensagens.Count,
            daFila);

        return true;
    }
}
