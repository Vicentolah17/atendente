namespace Atendente.Infrastructure.Uso;

/// <summary>
/// Preço por milhão de tokens de cada modelo, em dólares, para estimar o custo da IA por clínica.
/// Os valores ficam fora do código: mudam com o tempo e vêm da tabela de preços do provedor.
/// </summary>
/// <remarks>
/// Exemplo de chave: <c>PrecosDaIa:Modelos:claude-haiku-5-5:EntradaPorMilhao</c>.
/// Modelo sem preço continua funcionando: os tokens são contados e o custo fica zerado, com aviso no log.
/// </remarks>
public sealed class PrecosDaIaOptions
{
    public const string Secao = "PrecosDaIa";

    /// <summary>Pelo id do modelo, exatamente como a API devolve.</summary>
    public Dictionary<string, PrecoDoModelo> Modelos { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PrecoDoModelo
{
    /// <summary>Tokens de entrada lidos sem cache.</summary>
    public decimal EntradaPorMilhao { get; init; }

    public decimal SaidaPorMilhao { get; init; }

    public decimal LeituraDoCachePorMilhao { get; init; }

    public decimal EscritaNoCachePorMilhao { get; init; }
}
