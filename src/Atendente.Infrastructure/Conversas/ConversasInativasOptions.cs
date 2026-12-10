using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Conversas;

/// <summary>
/// Ajustes da rotina de conversas inativas. Todos têm valor padrão; a seção "ConversasInativas"
/// no appsettings é opcional. As 24 horas de inatividade não são ajuste: seguem a janela da Meta.
/// </summary>
public sealed class ConversasInativasOptions
{
    public const string Secao = "ConversasInativas";

    /// <summary>
    /// Quanto tempo a conversa fica com a equipe antes de voltar para o agente, contado da transferência.
    /// </summary>
    [Range(typeof(TimeSpan), "00:05:00", "23:00:00")]
    public TimeSpan TempoLimiteDoHandoff { get; init; } = TimeSpan.FromHours(2);

    /// <summary>De quanto em quanto tempo procurar conversas com prazo vencido.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan IntervaloDeVerificacao { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Quantas conversas olhar por vez.</summary>
    [Range(1, 1_000)]
    public int TamanhoDoLote { get; init; } = 100;
}

[OptionsValidator]
internal sealed partial class ConversasInativasOptionsValidator : IValidateOptions<ConversasInativasOptions>;
