namespace Atendente.Application.Ia;

/// <summary>
/// Porta para o modelo de IA. Os casos de uso montam o pedido (prompt, histórico e ferramentas)
/// sem saber qual provedor responde. A implementação padrão é a da Anthropic, na Infrastructure.
/// </summary>
/// <remarks>
/// Uma chamada é uma rodada: se o modelo pedir ferramentas, quem chama executa, acrescenta os
/// resultados às mensagens e chama de novo. O loop fica na Application, com limite de iterações.
/// </remarks>
public interface ILlmClient
{
    /// <exception cref="FalhaNaIaException">O provedor recusou o pedido ou não respondeu.</exception>
    Task<RespostaLlm> GerarAsync(PedidoLlm pedido, CancellationToken cancellationToken);
}
