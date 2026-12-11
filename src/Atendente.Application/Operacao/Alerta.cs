namespace Atendente.Application.Operacao;

/// <summary>
/// Um alerta para o operador da plataforma. Nunca leva dado de paciente (nome, telefone ou o que
/// ele escreveu): só o tipo, a clínica e um detalhe técnico.
/// </summary>
/// <param name="ClinicaId">A clínica afetada. Vazio: um problema da plataforma toda.</param>
public sealed record Alerta(TipoDeAlerta Tipo, Guid? ClinicaId, string Detalhe)
{
    public const int TamanhoMaximoDoErro = 300;

    /// <summary>
    /// Separa problemas do mesmo tipo na mesma clínica que não são o mesmo, como o limite de gasto
    /// de cada dia. Alertas com o mesmo tipo, clínica e agrupador são o mesmo problema.
    /// </summary>
    public string? Agrupador { get; init; }

    /// <summary>Por quanto tempo repetir o mesmo problema não gera outro alerta. Vazio: o padrão da configuração.</summary>
    public TimeSpan? Silencio { get; init; }

    /// <summary>O tipo da exceção e o começo da mensagem dela, sem pilha.</summary>
    public static string DescreverErro(Exception erro)
    {
        ArgumentNullException.ThrowIfNull(erro);
        var mensagem = erro.Message.Length > TamanhoMaximoDoErro ? erro.Message[..TamanhoMaximoDoErro] + "…" : erro.Message;
        return $"{erro.GetType().Name}: {mensagem}";
    }
}
