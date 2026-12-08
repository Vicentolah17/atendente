namespace Atendente.Domain.Mensageria;

/// <summary>
/// Quantas vezes tentar processar uma mensagem e quanto esperar entre as tentativas.
/// A espera dobra a cada falha: 10s, 20s, 40s... dando tempo para a IA ou a Meta se recuperarem.
/// </summary>
public sealed record PoliticaDeTentativas
{
    public PoliticaDeTentativas(int maximoDeTentativas, TimeSpan esperaInicial)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maximoDeTentativas, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(esperaInicial, TimeSpan.Zero);

        MaximoDeTentativas = maximoDeTentativas;
        EsperaInicial = esperaInicial;
    }

    public int MaximoDeTentativas { get; }

    public TimeSpan EsperaInicial { get; }

    /// <param name="tentativa">Número da tentativa que acabou de falhar, começando em 1.</param>
    public TimeSpan EsperaAposTentativa(int tentativa)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tentativa, 1);

        return EsperaInicial * Math.Pow(2, tentativa - 1);
    }
}
