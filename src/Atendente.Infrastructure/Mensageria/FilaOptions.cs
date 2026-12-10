using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Mensageria;

/// <summary>
/// Ajustes do worker da fila. Todos têm valor padrão; a seção "Fila" no appsettings é opcional.
/// </summary>
public sealed class FilaOptions
{
    public const string Secao = "Fila";

    /// <summary>Quantas vezes tentar antes de marcar a mensagem como Falhou.</summary>
    [Range(1, 20)]
    public int MaximoDeTentativas { get; init; } = 5;

    /// <summary>Espera depois da primeira falha. Dobra a cada nova falha.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan EsperaInicial { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>De quanto em quanto tempo olhar a fila quando ela está vazia.</summary>
    [Range(typeof(TimeSpan), "00:00:00.100", "00:01:00")]
    public TimeSpan IntervaloDeConsulta { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Quanto tempo uma mensagem fica reservada para um worker. Se ele cair, depois disso outro a retoma.
    /// Precisa ser maior que o processamento mais demorado (IA + envio).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:30", "01:00:00")]
    public TimeSpan TempoLimiteDeProcessamento { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Quanto esperar por mais mensagens do mesmo paciente antes de responder. Cada mensagem nova
    /// recomeça a espera do grupo, até <see cref="EsperaMaximaDoGrupo"/>.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:00:30")]
    public TimeSpan EsperaParaAgrupar { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Limite da espera, contado da primeira mensagem do grupo: quem escreve sem parar também
    /// recebe resposta.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:02:00")]
    public TimeSpan EsperaMaximaDoGrupo { get; init; } = TimeSpan.FromSeconds(15);
}

[OptionsValidator]
internal sealed partial class FilaOptionsValidator : IValidateOptions<FilaOptions>;
