using Atendente.Domain.Mensageria;

namespace Atendente.Application.Mensageria;

/// <summary>
/// Aviso da Meta sobre uma mensagem que enviamos, já traduzido do formato do webhook.
/// </summary>
/// <param name="Wamid">Id da mensagem enviada.</param>
/// <param name="Status">Etapa avisada.</param>
/// <param name="Erro">Motivo, quando o status é Falhou.</param>
public sealed record StatusRecebido(string Wamid, StatusEntrega Status, string? Erro);
