using Atendente.Domain.Atendimento;

namespace Atendente.Application.Conversas;

/// <summary>
/// Chamado pela rotina de conversas inativas, no escopo da clínica da conversa, para cada conversa
/// com algum prazo vencido.
/// </summary>
public interface IAplicarPrazosDaConversa
{
    Task<PrazoVencido> ExecutarAsync(Guid conversaId, TimeSpan tempoLimiteDoHandoff, CancellationToken cancellationToken);
}
