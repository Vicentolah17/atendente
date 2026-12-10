using Atendente.Application.Ia;
using Atendente.Domain.Uso;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Uso;

/// <summary>
/// Conta o uso da clínica do escopo: mensagens, conversas e tokens da IA com o custo estimado.
/// </summary>
/// <remarks>
/// Contar o uso nunca derruba o atendimento: se a gravação falhar, o erro vai para o log e a
/// resposta ao paciente segue. Uma exceção aqui faria o worker tentar de novo e mandar a mesma
/// resposta duas vezes.
/// </remarks>
public sealed class ContadorDeUso(IRegistroDeUso registro, ITabelaDePrecosDaIa precos, ILogger<ContadorDeUso> logger)
{
    /// <summary>Tokens e custo de chamadas à IA feitas com o modelo informado.</summary>
    public IncrementoDeUso DaIa(string modelo, UsoDeTokens uso)
    {
        ArgumentNullException.ThrowIfNull(uso);
        if (uso == UsoDeTokens.Zero)
        {
            return IncrementoDeUso.Nenhum;
        }

        var custo = precos.CustoEmUsd(modelo, uso);
        if (custo is null)
        {
            logger.LogWarning("Sem preço configurado para o modelo {Modelo}: os tokens são contados, o custo não", modelo);
        }

        return IncrementoDeUso.DaIa(uso.Entrada, uso.Saida, uso.CacheLeitura, uso.CacheEscrita, custo ?? 0m);
    }

    public async Task RegistrarAsync(IncrementoDeUso incremento, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(incremento);
        if (incremento.EhVazio)
        {
            return;
        }

        try
        {
            await registro.SomarAsync(incremento, agora, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Falha ao registrar o uso da clínica; o atendimento segue sem esta contagem");
        }
    }
}
