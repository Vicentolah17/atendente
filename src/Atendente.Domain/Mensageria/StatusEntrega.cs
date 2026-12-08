namespace Atendente.Domain.Mensageria;

/// <summary>
/// Caminho de uma mensagem enviada, na ordem em que acontece. A Meta avisa cada etapa por webhook.
/// </summary>
public enum StatusEntrega
{
    /// <summary>A Cloud API aceitou o pedido de envio e devolveu o wamid.</summary>
    Aceita,

    /// <summary>Saiu dos servidores da Meta ("sent").</summary>
    Enviada,

    /// <summary>Chegou no celular do paciente ("delivered").</summary>
    Entregue,

    /// <summary>O paciente abriu a conversa ("read").</summary>
    Lida,

    /// <summary>Não foi possível entregar ("failed").</summary>
    Falhou,
}
