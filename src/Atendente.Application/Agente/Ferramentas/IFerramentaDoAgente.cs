using System.Text.Json;
using Atendente.Application.Ia;

namespace Atendente.Application.Agente.Ferramentas;

/// <summary>
/// Uma ferramenta que a IA pode pedir durante o atendimento. Toda ferramenta lê ou grava só dados
/// da clínica atual: as consultas passam pelo filtro de clínica e o paciente vem do contexto.
/// </summary>
public interface IFerramentaDoAgente
{
    /// <summary>Nome, descrição e esquema de entrada, como a IA vê a ferramenta.</summary>
    FerramentaLlm Definicao { get; }

    /// <summary>Executa o pedido e devolve o resultado em JSON, para a IA ler.</summary>
    /// <exception cref="EntradaInvalidaException">A entrada mandada pela IA não serve.</exception>
    Task<string> ExecutarAsync(JsonElement entrada, ContextoDasFerramentas contexto, CancellationToken cancellationToken);
}
