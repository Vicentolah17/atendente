using Atendente.Domain.Mensageria;

namespace Atendente.Application.Recepcao;

/// <summary>
/// Chamado pelo worker de avisos, no escopo da clínica do handoff, para cada aviso pendente.
/// Falha de envio não sobe: fica registrada no handoff, que volta a ser tentado com espera crescente.
/// </summary>
public interface IAvisarRecepcao
{
    Task ExecutarAsync(Guid handoffId, PoliticaDeTentativas politica, CancellationToken cancellationToken);
}
