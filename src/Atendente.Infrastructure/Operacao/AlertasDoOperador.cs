using System.Threading.Channels;
using Atendente.Application.Operacao;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.Operacao;

/// <summary>
/// Recebe os alertas e os põe numa fila em memória, que o <see cref="EnviadorDeAlertas"/> esvazia.
/// O mesmo problema (tipo, clínica e agrupador) fica em silêncio por um tempo depois de alertado.
/// </summary>
/// <remarks>
/// Fila e silêncio só em memória: a plataforma roda num processo só. Se ela reiniciar, um problema
/// que continua pode ser alertado de novo, o que é melhor do que perder o alerta.
/// </remarks>
public sealed class AlertasDoOperador(
    TimeProvider relogio,
    IOptions<AlertasOptions> opcoes,
    ILogger<AlertasDoOperador> logger) : IAlertasDoOperador
{
    private const int CapacidadeDaFila = 100;

    private const int LimpezaAcimaDe = 500;

    private readonly Channel<Alerta> _fila = Channel.CreateBounded<Alerta>(
        new BoundedChannelOptions(CapacidadeDaFila) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    private readonly Dictionary<string, DateTimeOffset> _silenciadosAte = [];

    private readonly Lock _trava = new();

    /// <summary>Os alertas esperando envio.</summary>
    public ChannelReader<Alerta> Pendentes => _fila.Reader;

    public void Alertar(Alerta alerta)
    {
        ArgumentNullException.ThrowIfNull(alerta);

        var agora = relogio.GetUtcNow();
        var chave = $"{alerta.Tipo}|{alerta.ClinicaId}|{alerta.Agrupador}";
        lock (_trava)
        {
            if (_silenciadosAte.TryGetValue(chave, out var ate) && ate > agora)
            {
                logger.LogInformation("Alerta {Tipo} da clínica {ClinicaId} em silêncio até {Ate}", alerta.Tipo, alerta.ClinicaId, ate);
                return;
            }

            _silenciadosAte[chave] = agora + (alerta.Silencio ?? opcoes.Value.SilencioEntreAlertasIguais);
            if (_silenciadosAte.Count > LimpezaAcimaDe)
            {
                foreach (var vencida in _silenciadosAte.Where(s => s.Value <= agora).Select(s => s.Key).ToList())
                {
                    _silenciadosAte.Remove(vencida);
                }
            }
        }

        if (!_fila.Writer.TryWrite(alerta))
        {
            logger.LogError("Fila de alertas cheia: o alerta {Tipo} da clínica {ClinicaId} foi descartado", alerta.Tipo, alerta.ClinicaId);
        }
    }
}
