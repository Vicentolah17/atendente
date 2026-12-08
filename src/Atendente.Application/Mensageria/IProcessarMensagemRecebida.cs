namespace Atendente.Application.Mensageria;

/// <summary>
/// Caso de uso chamado pelo worker para cada mensagem da fila.
/// Qualquer exceção conta como falha, e a mensagem volta para a fila com espera crescente.
/// </summary>
public interface IProcessarMensagemRecebida
{
    Task ExecutarAsync(MensagemRecebida mensagem, CancellationToken cancellationToken);
}
