namespace Atendente.Application.Mensageria;

/// <summary>
/// Mensagem de um paciente já traduzida do formato da Meta para o que a Application entende.
/// </summary>
/// <param name="Wamid">Id da mensagem na Meta.</param>
/// <param name="PhoneNumberId">Número da clínica que recebeu a mensagem. Na Fase 2, identifica a clínica.</param>
/// <param name="Remetente">Número de quem mandou, usado para responder.</param>
/// <param name="Tipo">Tipo na Meta: text, image, audio...</param>
/// <param name="Texto">Conteúdo, quando o tipo é text.</param>
public sealed record MensagemRecebida(
    string Wamid,
    string PhoneNumberId,
    string Remetente,
    string Tipo,
    string? Texto);
