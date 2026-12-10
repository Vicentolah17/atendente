using Atendente.Domain.Clinicas;

namespace Atendente.Application.Agenda;

/// <summary>
/// Como o agendamento acontece numa clínica. Cada <see cref="TipoAgenda"/> tem uma implementação,
/// e a clínica escolhe a sua na configuração do agente.
/// </summary>
/// <remarks>
/// A padrão (<see cref="SolicitacaoAgenda"/>) só registra o pedido para a recepção confirmar. Uma
/// integração com a agenda da clínica entra como outra implementação, sem mudar a ferramenta do agente.
/// </remarks>
public interface IAgenda
{
    TipoAgenda Tipo { get; }

    /// <summary>
    /// Atende ao pedido do paciente. As alterações ficam no DbContext do atendimento e são gravadas
    /// junto com a resposta do agente.
    /// </summary>
    Task<ResultadoDoAgendamento> SolicitarAsync(PedidoDeAgendamento pedido, CancellationToken cancellationToken);
}
