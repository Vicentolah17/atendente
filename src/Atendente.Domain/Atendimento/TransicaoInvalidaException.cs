namespace Atendente.Domain.Atendimento;

/// <summary>Pedido de mudança de estado que a máquina de estados da conversa não permite.</summary>
public sealed class TransicaoInvalidaException(EstadoConversa de, EstadoConversa para, MotivoTransicao motivo)
    : InvalidOperationException($"A conversa não pode ir de {de} para {para} por {motivo}.")
{
    public EstadoConversa De { get; } = de;

    public EstadoConversa Para { get; } = para;

    public MotivoTransicao Motivo { get; } = motivo;
}
