using System.Collections.Concurrent;
using Atendente.Application.Operacao;

namespace Atendente.Integration.Tests.Operacao;

/// <summary>Faz o papel dos alertas ao operador: só guarda o que recebeu, sem silêncio nem envio.</summary>
internal sealed class AlertasDeTeste : IAlertasDoOperador
{
    public ConcurrentQueue<Alerta> Recebidos { get; } = new();

    public void Alertar(Alerta alerta) => Recebidos.Enqueue(alerta);

    public IReadOnlyList<Alerta> DoTipo(TipoDeAlerta tipo) => Recebidos.Where(a => a.Tipo == tipo).ToList();
}
