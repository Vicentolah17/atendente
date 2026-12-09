using System.Text.Json;

namespace Atendente.Application.Ia;

/// <summary>Um pedaço do conteúdo de uma mensagem trocada com o modelo.</summary>
public abstract record BlocoLlm;

public sealed record TextoLlm(string Texto) : BlocoLlm;

/// <summary>
/// Raciocínio do modelo. Vem sem texto legível (ou só um resumo) e com uma assinatura. Num loop de
/// ferramentas, precisa voltar intacto na mensagem do assistente, como chegou.
/// </summary>
public sealed record PensamentoLlm(string Texto, string Assinatura) : BlocoLlm;

/// <summary>Raciocínio que o provedor devolve criptografado. Também volta intacto no loop.</summary>
public sealed record PensamentoOcultoLlm(string Dados) : BlocoLlm;

/// <summary>O modelo pediu para executar uma ferramenta. A entrada é um objeto JSON.</summary>
public sealed record UsoDeFerramentaLlm(string Id, string Nome, JsonElement Entrada) : BlocoLlm;

/// <summary>Resposta de uma ferramenta, ligada ao pedido pelo id. Com erro, o modelo sabe que falhou.</summary>
public sealed record ResultadoDeFerramentaLlm(string UsoId, string Conteudo, bool Erro = false) : BlocoLlm;
