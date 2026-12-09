using System.Text.Json;

namespace Atendente.Application.Ia;

/// <summary>Tudo o que vai numa chamada ao modelo.</summary>
/// <param name="Sistema">O prompt de sistema montado em camadas.</param>
/// <param name="Mensagens">A conversa, em ordem, começando pelo usuário.</param>
public sealed record PedidoLlm(string Sistema, IReadOnlyList<MensagemLlm> Mensagens)
{
    public IReadOnlyList<FerramentaLlm> Ferramentas { get; init; } = [];

    /// <summary>Modelo escolhido pela clínica. Vazio: o padrão da configuração.</summary>
    public string? Modelo { get; init; }

    /// <summary>Limite de tokens da resposta definido pela clínica. Vazio: o padrão da configuração.</summary>
    public int? MaxTokens { get; init; }
}

public enum PapelLlm
{
    Usuario,
    Assistente,
}

public sealed record MensagemLlm(PapelLlm Papel, IReadOnlyList<BlocoLlm> Conteudo)
{
    public static MensagemLlm DoUsuario(string texto) => new(PapelLlm.Usuario, [new TextoLlm(texto)]);

    public static MensagemLlm DoUsuario(params IReadOnlyList<BlocoLlm> conteudo) => new(PapelLlm.Usuario, conteudo);

    /// <summary>Repete a resposta do modelo como veio, para continuar o loop de ferramentas.</summary>
    public static MensagemLlm DoAssistente(IReadOnlyList<BlocoLlm> conteudo) => new(PapelLlm.Assistente, conteudo);
}

/// <summary>Uma ferramenta que o modelo pode pedir para executar.</summary>
/// <param name="Nome">Nome que o modelo usa para pedir, como buscar_procedimentos.</param>
/// <param name="Descricao">Quando e para que usar. É o que o modelo lê para decidir.</param>
/// <param name="EsquemaDeEntrada">JSON Schema da entrada: um objeto com properties e required.</param>
public sealed record FerramentaLlm(string Nome, string Descricao, JsonElement EsquemaDeEntrada);
