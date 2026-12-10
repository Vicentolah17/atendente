namespace Atendente.Application.Mensageria;

/// <summary>
/// Caso de uso chamado pelo worker para cada grupo da fila: mensagens seguidas de um paciente,
/// na ordem em que chegaram, respondidas de uma vez.
/// Qualquer exceção conta como falha, e o grupo inteiro volta para a fila com espera crescente.
/// Uma <see cref="Ia.FalhaNaIaException"/> não transitória é definitiva: o grupo sai da fila na hora
/// e o paciente recebe a mensagem fixa (<see cref="IAvisarFalhaNoAtendimento"/>).
/// </summary>
public interface IProcessarMensagemRecebida
{
    /// <param name="mensagens">Pelo menos uma; todas do mesmo remetente e do mesmo número da clínica.</param>
    Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken);
}
