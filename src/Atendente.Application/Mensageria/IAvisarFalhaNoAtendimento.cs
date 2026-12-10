namespace Atendente.Application.Mensageria;

/// <summary>
/// Chamado pelo worker quando um grupo de mensagens falha de vez (tentativas esgotadas ou erro
/// que não muda tentando de novo): o paciente não pode ficar sem resposta.
/// </summary>
public interface IAvisarFalhaNoAtendimento
{
    Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken);
}
