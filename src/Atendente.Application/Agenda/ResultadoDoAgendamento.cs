namespace Atendente.Application.Agenda;

/// <summary>O que aconteceu com o pedido, para o agente contar ao paciente.</summary>
/// <param name="SolicitacaoId">O pedido registrado, novo ou já existente.</param>
/// <param name="ProximoPasso">O que o agente deve dizer que vem a seguir, como "a equipe vai confirmar o horário".</param>
public sealed record ResultadoDoAgendamento(Guid SolicitacaoId, SituacaoDoPedido Situacao, string ProximoPasso);

public enum SituacaoDoPedido
{
    /// <summary>Pedido novo.</summary>
    Registrado,

    /// <summary>Já havia um pedido pendente do mesmo procedimento: a preferência foi trocada.</summary>
    Atualizado,

    /// <summary>Já havia um pedido pendente igual: nada mudou.</summary>
    JaRegistrado,
}
