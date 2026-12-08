using Atendente.Application.WhatsApp;

namespace Atendente.Integration.Tests.Mensageria;

/// <summary>
/// Faz o papel do IWhatsAppGateway: guarda o que seria enviado e devolve wamids fictícios.
/// </summary>
internal sealed class WhatsAppFalso : IWhatsAppGateway
{
    private int _enviadas;

    public List<(string PhoneNumberId, string Destinatario, string Texto, string Wamid)> Enviadas { get; } = [];

    public Exception? FalharCom { get; set; }

    public Task<string> EnviarTextoAsync(
        string phoneNumberId, string destinatario, string texto, CancellationToken cancellationToken)
    {
        if (FalharCom is not null)
        {
            throw FalharCom;
        }

        var wamid = $"wamid.resposta-{Guid.NewGuid():N}-{Interlocked.Increment(ref _enviadas)}";
        Enviadas.Add((phoneNumberId, destinatario, texto, wamid));
        return Task.FromResult(wamid);
    }
}
