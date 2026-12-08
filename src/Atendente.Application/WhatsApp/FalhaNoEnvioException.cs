namespace Atendente.Application.WhatsApp;

/// <summary>
/// O envio pelo WhatsApp não deu certo: erro devolvido pela Meta, timeout ou falha de rede.
/// Quem chama decide se tenta de novo.
/// </summary>
public sealed class FalhaNoEnvioException : Exception
{
    public FalhaNoEnvioException(string message, int? codigoErro = null, Exception? innerException = null)
        : base(message, innerException)
    {
        CodigoErro = codigoErro;
    }

    /// <summary>Código de erro da Meta (error.code), quando ela respondeu com um.</summary>
    public int? CodigoErro { get; }
}
