namespace Atendente.Application.Ia;

/// <summary>O que o modelo devolveu numa rodada.</summary>
/// <param name="Id">Id da mensagem no provedor, útil para cruzar com os logs dele.</param>
/// <param name="Modelo">O modelo que de fato respondeu.</param>
public sealed record RespostaLlm(
    string Id,
    string Modelo,
    IReadOnlyList<BlocoLlm> Conteudo,
    MotivoParada MotivoParada,
    UsoDeTokens Uso)
{
    /// <summary>Os textos da resposta, na ordem, separados por linha em branco.</summary>
    public string Texto => string.Join("\n\n", Conteudo.OfType<TextoLlm>().Select(t => t.Texto));

    public IReadOnlyList<UsoDeFerramentaLlm> UsosDeFerramenta => [.. Conteudo.OfType<UsoDeFerramentaLlm>()];
}

/// <summary>Por que o modelo parou de escrever.</summary>
public enum MotivoParada
{
    /// <summary>Terminou a resposta.</summary>
    Fim,

    /// <summary>Quer que uma ou mais ferramentas sejam executadas antes de continuar.</summary>
    UsoDeFerramenta,

    /// <summary>Bateu no limite de tokens: a resposta veio cortada.</summary>
    LimiteDeTokens,

    /// <summary>Encontrou uma sequência de parada.</summary>
    SequenciaDeParada,

    /// <summary>O provedor pausou uma rodada longa; basta chamar de novo com a resposta.</summary>
    Pausa,

    /// <summary>O provedor se recusou a responder por política de segurança.</summary>
    Recusa,

    /// <summary>Motivo que esta versão ainda não conhece.</summary>
    Outro,
}

/// <summary>Tokens consumidos numa rodada. É a base do custo por clínica.</summary>
/// <param name="Entrada">Tokens de entrada lidos sem cache.</param>
/// <param name="Saida">Tokens escritos pelo modelo, incluindo o raciocínio.</param>
/// <param name="CacheLeitura">Tokens de entrada lidos do cache de prompt (mais baratos).</param>
/// <param name="CacheEscrita">Tokens de entrada gravados no cache de prompt (um pouco mais caros).</param>
public sealed record UsoDeTokens(long Entrada, long Saida, long CacheLeitura = 0, long CacheEscrita = 0)
{
    public static readonly UsoDeTokens Zero = new(0, 0);

    public long TotalEntrada => Entrada + CacheLeitura + CacheEscrita;

    /// <summary>Soma o uso de várias chamadas, como as rodadas do loop de ferramentas.</summary>
    public static UsoDeTokens operator +(UsoDeTokens a, UsoDeTokens b) =>
        new(a.Entrada + b.Entrada, a.Saida + b.Saida, a.CacheLeitura + b.CacheLeitura, a.CacheEscrita + b.CacheEscrita);
}
