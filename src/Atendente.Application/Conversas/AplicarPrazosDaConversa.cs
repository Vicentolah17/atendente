using Atendente.Application.Persistencia;
using Atendente.Domain.Atendimento;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Conversas;

/// <summary>
/// Encerra a conversa que ficou 24 horas sem mensagem e devolve ao agente a que passou do tempo
/// limite com a equipe, fechando o handoff. Não envia nada ao paciente: o agente responde quando
/// ele escrever de novo.
/// </summary>
public sealed class AplicarPrazosDaConversa(
    IAppDbContext banco,
    TimeProvider relogio,
    ILogger<AplicarPrazosDaConversa> logger) : IAplicarPrazosDaConversa
{
    public async Task<PrazoVencido> ExecutarAsync(Guid conversaId, TimeSpan tempoLimiteDoHandoff, CancellationToken cancellationToken)
    {
        // Os handoffs abertos vêm junto: são eles que fecham quando a conversa sai da equipe.
        var conversa = await banco.Conversas
            .Include(c => c.Handoffs.Where(h => h.ResolvidoEm == null))
            .SingleOrDefaultAsync(c => c.Id == conversaId, cancellationToken);
        if (conversa is null)
        {
            return PrazoVencido.Nenhum;
        }

        // O prazo é conferido de novo aqui: o paciente pode ter escrito depois que a rotina olhou.
        var vencido = conversa.AplicarPrazos(relogio.GetUtcNow(), tempoLimiteDoHandoff);
        if (vencido == PrazoVencido.Nenhum)
        {
            return vencido;
        }

        // Se o atendimento gravar a conversa ao mesmo tempo, o xmin recusa esta gravação e a rotina
        // confere de novo na próxima volta.
        await banco.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Conversa {ConversaId}: prazo vencido ({Prazo}), agora {Estado}", conversa.Id, vencido, conversa.Estado);
        return vencido;
    }
}
