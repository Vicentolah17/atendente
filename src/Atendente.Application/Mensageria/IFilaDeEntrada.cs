namespace Atendente.Application.Mensageria;

/// <summary>A fila de mensagens recebidas, vista pelos casos de uso.</summary>
public interface IFilaDeEntrada
{
    /// <summary>
    /// Apaga, na clínica do escopo, as mensagens de um remetente que a fila já terminou (processadas
    /// ou com falha definitiva). As que ainda vão ser processadas ficam.
    /// </summary>
    /// <returns>Quantas foram apagadas.</returns>
    Task<int> ApagarTerminadasDoRemetenteAsync(string remetente, CancellationToken cancellationToken);
}
