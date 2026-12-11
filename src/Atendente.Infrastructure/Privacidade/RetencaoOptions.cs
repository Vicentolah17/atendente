using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Privacidade;

/// <summary>
/// Ajustes da rotina de retenção. Todos têm valor padrão; a seção "Retencao" no appsettings é
/// opcional. O prazo em si não é ajuste daqui: cada clínica tem o seu.
/// </summary>
public sealed class RetencaoOptions
{
    public const string Secao = "Retencao";

    /// <summary>De quanto em quanto tempo procurar pacientes com o prazo vencido.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "1.00:00:00")]
    public TimeSpan IntervaloDeVerificacao { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Quantos pacientes apagar por vez.</summary>
    [Range(1, 1_000)]
    public int TamanhoDoLote { get; init; } = 100;
}

[OptionsValidator]
internal sealed partial class RetencaoOptionsValidator : IValidateOptions<RetencaoOptions>;
