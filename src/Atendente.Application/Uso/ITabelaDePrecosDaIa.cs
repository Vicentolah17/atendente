using Atendente.Application.Ia;

namespace Atendente.Application.Uso;

/// <summary>Preço por token de cada modelo de IA, vindo da configuração.</summary>
public interface ITabelaDePrecosDaIa
{
    /// <summary>Custo em dólares do uso informado. Nulo quando não há preço configurado para o modelo.</summary>
    decimal? CustoEmUsd(string modelo, UsoDeTokens uso);
}
