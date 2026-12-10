using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Recepcao;

/// <summary>
/// Ajustes do worker que avisa a recepção dos handoffs. Todos têm valor padrão; a seção
/// "AvisosDaRecepcao" no appsettings é opcional.
/// </summary>
public sealed class AvisosDaRecepcaoOptions
{
    public const string Secao = "AvisosDaRecepcao";

    /// <summary>Quantas vezes tentar enviar o template antes de desistir do aviso.</summary>
    [Range(1, 20)]
    public int MaximoDeTentativas { get; init; } = 5;

    /// <summary>Espera depois da primeira falha. Dobra a cada nova falha.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan EsperaInicial { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>De quanto em quanto tempo procurar avisos pendentes quando não há nenhum.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:05:00")]
    public TimeSpan IntervaloDeConsulta { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Quanto tempo um aviso fica reservado para um worker. Se ele cair no meio do envio,
    /// depois disso outro retoma.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:30", "01:00:00")]
    public TimeSpan TempoLimiteDoEnvio { get; init; } = TimeSpan.FromMinutes(2);
}

[OptionsValidator]
internal sealed partial class AvisosDaRecepcaoOptionsValidator : IValidateOptions<AvisosDaRecepcaoOptions>;
