using Atendente.Application.Ia;
using Atendente.Application.Uso;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Uso;

/// <summary>
/// Calcula o custo pelo preço configurado do modelo. Mudança de preço na configuração vale a partir
/// da próxima chamada; o que já foi somado ao mês fica com o preço da época.
/// </summary>
internal sealed class TabelaDePrecosDaIa(IOptionsMonitor<PrecosDaIaOptions> opcoes) : ITabelaDePrecosDaIa
{
    private const decimal UmMilhao = 1_000_000m;

    // Só o id exato: por prefixo, um preço de "claude-opus-5" valeria para "claude-opus-5-5".
    public decimal? CustoEmUsd(string modelo, UsoDeTokens uso)
    {
        ArgumentNullException.ThrowIfNull(uso);
        if (string.IsNullOrWhiteSpace(modelo) || !opcoes.CurrentValue.Modelos.TryGetValue(modelo, out var preco))
        {
            return null;
        }

        return ((uso.Entrada * preco.EntradaPorMilhao)
            + (uso.Saida * preco.SaidaPorMilhao)
            + (uso.CacheLeitura * preco.LeituraDoCachePorMilhao)
            + (uso.CacheEscrita * preco.EscritaNoCachePorMilhao)) / UmMilhao;
    }
}
