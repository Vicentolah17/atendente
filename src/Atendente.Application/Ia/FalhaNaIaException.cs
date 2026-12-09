namespace Atendente.Application.Ia;

/// <summary>
/// A chamada ao modelo de IA não deu certo. Transitória (limite de uso, sobrecarga, rede, timeout)
/// vale tentar de novo mais tarde; definitiva (pedido inválido, chave errada) não adianta repetir.
/// </summary>
public sealed class FalhaNaIaException : Exception
{
    public FalhaNaIaException(string message, bool transitoria, int? statusHttp = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Transitoria = transitoria;
        StatusHttp = statusHttp;
    }

    public bool Transitoria { get; }

    /// <summary>Status HTTP devolvido pelo provedor, quando houve resposta.</summary>
    public int? StatusHttp { get; }
}
