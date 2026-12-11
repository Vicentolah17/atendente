using Atendente.Application.Persistencia;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Uso;

/// <summary>
/// Confere, antes de chamar a IA, os limites de uso da clínica do escopo: mensagens de um paciente
/// por dia e gasto da clínica com a IA por dia. O dia é o do fuso da clínica.
/// </summary>
/// <remarks>
/// O gasto é conferido antes de cada chamada, não durante: a chamada que estava em andamento quando o
/// limite foi atingido termina, e o gasto do dia pode passar um pouco do limite.
/// </remarks>
public sealed class LimitesDeUso(IAppDbContext banco)
{
    /// <summary>
    /// O limite que impede a IA de responder agora. O do paciente vem primeiro: quem passou do
    /// limite dele não vai para a equipe só porque a clínica também passou do dela.
    /// </summary>
    /// <remarks>As mensagens que acabaram de chegar já precisam estar gravadas: elas entram na conta.</remarks>
    public async Task<LimiteDeUso> VerificarAsync(Clinica clinica, Conversa conversa, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        ArgumentNullException.ThrowIfNull(conversa);

        var inicioDoDia = InicioDoDia(clinica, agora);
        var conversaId = conversa.Id;
        var mensagensHoje = await banco.Mensagens.CountAsync(
            m => m.ConversaId == conversaId && m.Direcao == DirecaoMensagem.Entrada && m.CriadaEm >= inicioDoDia,
            cancellationToken);
        if (mensagensHoje > clinica.Agente.MensagensPorPacientePorDiaEmUso)
        {
            return LimiteDeUso.MensagensDoPaciente;
        }

        var hoje = GastoDiario.DiaDe(clinica.HorarioLocal(agora));
        var gastoHoje = await banco.GastosDiarios
            .Where(g => g.Dia == hoje)
            .Select(g => (decimal?)g.CustoEstimadoIaUsd)
            .SingleOrDefaultAsync(cancellationToken) ?? 0m;

        return gastoHoje >= clinica.Agente.GastoDiarioMaximoEmUsoUsd ? LimiteDeUso.GastoDaClinica : LimiteDeUso.Nenhum;
    }

    /// <summary>Se a conversa já recebeu hoje a mensagem que começa com <paramref name="aviso"/>.</summary>
    public Task<bool> JaAvisouHojeAsync(Clinica clinica, Conversa conversa, string aviso, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clinica);
        ArgumentNullException.ThrowIfNull(conversa);

        var inicioDoDia = InicioDoDia(clinica, agora);
        var conversaId = conversa.Id;
        return banco.Mensagens.AnyAsync(
            m => m.ConversaId == conversaId && m.Direcao == DirecaoMensagem.Saida && m.CriadaEm >= inicioDoDia && m.Conteudo.StartsWith(aviso),
            cancellationToken);
    }

    private static DateTimeOffset InicioDoDia(Clinica clinica, DateTimeOffset agora) =>
        clinica.InicioDoDia(GastoDiario.DiaDe(clinica.HorarioLocal(agora)));
}
