namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// A IA pediu uma ferramenta com entrada que não serve. A mensagem volta para ela como erro,
/// para que corrija o pedido, então deve dizer o que está errado.
/// </summary>
public sealed class EntradaInvalidaException(string message, Exception? innerException = null)
    : Exception(message, innerException);
