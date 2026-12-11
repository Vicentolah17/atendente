using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Operacao;

/// <summary>
/// Para onde vão os alertas ao operador e de quanto em quanto tempo as filas são conferidas.
/// Sem o bot do Telegram configurado, os alertas vão só para o log (bom para desenvolvimento).
/// </summary>
public sealed class AlertasOptions
{
    public const string Secao = "Alertas";

    /// <summary>Token do bot, dado pelo @BotFather. É segredo: só por variável de ambiente ou user-secrets.</summary>
    public string? TelegramTokenDoBot { get; init; }

    /// <summary>A conversa (chat_id) em que o bot escreve: a do operador com o bot.</summary>
    public string? TelegramChatId { get; init; }

    /// <summary>Depois de um alerta, o mesmo problema fica em silêncio por este tempo, para uma pane não virar uma enxurrada.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan SilencioEntreAlertasIguais { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>De quanto em quanto tempo conferir se as filas andam.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan IntervaloDeVerificacao { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Mensagem ou aviso atrasado mais que isso, além da hora em que devia ser processado, é fila travada.</summary>
    [Range(typeof(TimeSpan), "00:01:00", "1.00:00:00")]
    public TimeSpan FilaTravadaDepoisDe { get; init; } = TimeSpan.FromMinutes(10);

    public bool TelegramConfigurado =>
        !string.IsNullOrWhiteSpace(TelegramTokenDoBot) && !string.IsNullOrWhiteSpace(TelegramChatId);
}

[OptionsValidator]
internal sealed partial class AlertasOptionsValidator : IValidateOptions<AlertasOptions>;
