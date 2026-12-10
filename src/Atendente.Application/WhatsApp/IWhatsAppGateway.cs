namespace Atendente.Application.WhatsApp;

/// <summary>
/// Porta de saída para o WhatsApp. A Application pede "mande este texto" sem saber de HTTP nem da Meta.
/// </summary>
public interface IWhatsAppGateway
{
    /// <summary>Tamanho máximo do texto aceito pela Cloud API.</summary>
    const int TamanhoMaximoTexto = 4096;

    /// <summary>
    /// Envia uma mensagem de texto e devolve o wamid que a Meta deu a ela.
    /// </summary>
    /// <param name="phoneNumberId">Número da clínica que envia, o mesmo que recebeu a mensagem do paciente.</param>
    /// <param name="destinatario">Número do paciente como veio no webhook, no campo "from".</param>
    /// <exception cref="FalhaNoEnvioException">A Meta recusou a mensagem, não respondeu, ou o número não é da clínica atual.</exception>
    Task<string> EnviarTextoAsync(string phoneNumberId, string destinatario, string texto, CancellationToken cancellationToken);

    /// <summary>
    /// Envia um template aprovado e devolve o wamid. Template é o único tipo de mensagem que a Meta
    /// aceita fora da janela de 24 horas, como para quem nunca escreveu para o número da clínica.
    /// </summary>
    /// <param name="phoneNumberId">Número da clínica que envia; o template precisa estar aprovado na conta dele.</param>
    /// <param name="destinatario">Só dígitos, com o código do país.</param>
    /// <exception cref="FalhaNoEnvioException">A Meta recusou a mensagem, não respondeu, ou o número não é da clínica atual.</exception>
    Task<string> EnviarTemplateAsync(string phoneNumberId, string destinatario, TemplateWhatsApp template, CancellationToken cancellationToken);
}
