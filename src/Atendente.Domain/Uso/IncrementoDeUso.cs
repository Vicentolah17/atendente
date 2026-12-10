namespace Atendente.Domain.Uso;

/// <summary>
/// O que somar ao uso do mês da clínica. Os valores nunca são negativos: uso só cresce.
/// Vários incrementos se juntam com <c>+</c> e são gravados de uma vez.
/// </summary>
public sealed record IncrementoDeUso
{
    public static readonly IncrementoDeUso Nenhum = new();

    private IncrementoDeUso()
    {
    }

    public int Conversas { get; private init; }

    public int MensagensRecebidas { get; private init; }

    public int MensagensServico { get; private init; }

    public int MensagensUtilidade { get; private init; }

    public int MensagensMarketing { get; private init; }

    public long TokensEntrada { get; private init; }

    public long TokensSaida { get; private init; }

    public long TokensCacheLeitura { get; private init; }

    public long TokensCacheEscrita { get; private init; }

    /// <summary>Custo da IA em dólares, pelo preço por token configurado. Zero quando o preço do modelo não é conhecido.</summary>
    public decimal CustoEstimadoIaUsd { get; private init; }

    public static IncrementoDeUso DeConversaIniciada() => new() { Conversas = 1 };

    public static IncrementoDeUso DeMensagensRecebidas(int quantidade)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quantidade);
        return new() { MensagensRecebidas = quantidade };
    }

    public static IncrementoDeUso DeMensagemEnviada(CategoriaMeta categoria) => categoria switch
    {
        CategoriaMeta.Servico => new() { MensagensServico = 1 },
        CategoriaMeta.Utilidade => new() { MensagensUtilidade = 1 },
        CategoriaMeta.Marketing => new() { MensagensMarketing = 1 },
        _ => throw new ArgumentOutOfRangeException(nameof(categoria), categoria, "Categoria da Meta desconhecida."),
    };

    /// <summary>Tokens de uma ou mais chamadas à IA e o custo estimado delas.</summary>
    public static IncrementoDeUso DaIa(long entrada, long saida, long cacheLeitura, long cacheEscrita, decimal custoEstimadoUsd)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(entrada);
        ArgumentOutOfRangeException.ThrowIfNegative(saida);
        ArgumentOutOfRangeException.ThrowIfNegative(cacheLeitura);
        ArgumentOutOfRangeException.ThrowIfNegative(cacheEscrita);
        ArgumentOutOfRangeException.ThrowIfNegative(custoEstimadoUsd);

        return new()
        {
            TokensEntrada = entrada,
            TokensSaida = saida,
            TokensCacheLeitura = cacheLeitura,
            TokensCacheEscrita = cacheEscrita,
            CustoEstimadoIaUsd = custoEstimadoUsd,
        };
    }

    public bool EhVazio => this == Nenhum;

    public static IncrementoDeUso operator +(IncrementoDeUso a, IncrementoDeUso b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);

        return new()
        {
            Conversas = a.Conversas + b.Conversas,
            MensagensRecebidas = a.MensagensRecebidas + b.MensagensRecebidas,
            MensagensServico = a.MensagensServico + b.MensagensServico,
            MensagensUtilidade = a.MensagensUtilidade + b.MensagensUtilidade,
            MensagensMarketing = a.MensagensMarketing + b.MensagensMarketing,
            TokensEntrada = a.TokensEntrada + b.TokensEntrada,
            TokensSaida = a.TokensSaida + b.TokensSaida,
            TokensCacheLeitura = a.TokensCacheLeitura + b.TokensCacheLeitura,
            TokensCacheEscrita = a.TokensCacheEscrita + b.TokensCacheEscrita,
            CustoEstimadoIaUsd = a.CustoEstimadoIaUsd + b.CustoEstimadoIaUsd,
        };
    }
}
