namespace Atendente.Domain.Clinicas;

/// <summary>
/// Preço de um procedimento, em reais. Junta o tipo e o valor para que não existam combinações
/// sem sentido, como preço fixo sem valor ou "sob avaliação" com valor.
/// </summary>
public sealed record Preco
{
    public const decimal ValorMaximo = 1_000_000m;

    public TipoPreco Tipo { get; }

    /// <summary>Em reais, com centavos. Vazio quando o preço é sob avaliação.</summary>
    public decimal? Valor { get; }

    // Também usado pelo EF Core ao ler do banco.
    private Preco(TipoPreco tipo, decimal? valor)
    {
        Tipo = tipo;
        Valor = valor;
    }

    public static Preco Fixo(decimal valor) => new(TipoPreco.Fixo, ValidarValor(valor));

    public static Preco APartirDe(decimal valor) => new(TipoPreco.APartirDe, ValidarValor(valor));

    public static Preco SobAvaliacao() => new(TipoPreco.SobAvaliacao, null);

    private static decimal ValidarValor(decimal valor)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(valor);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(valor, ValorMaximo);

        if (decimal.Round(valor, 2) != valor)
        {
            throw new ArgumentException("O valor deve ter no máximo duas casas decimais (centavos).", nameof(valor));
        }

        return valor;
    }
}
