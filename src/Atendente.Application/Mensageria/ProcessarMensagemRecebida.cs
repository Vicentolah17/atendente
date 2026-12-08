using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Mensageria;

/// <summary>
/// Agente eco: devolve ao paciente o mesmo texto que ele mandou.
/// Serve só para validar o caminho completo (Meta → webhook → fila → worker → Meta).
/// Na Fase 3, a IA toma o lugar do eco.
/// </summary>
public sealed class ProcessarMensagemRecebida(
    IWhatsAppGateway whatsApp,
    IAppDbContext contexto,
    TimeProvider relogio,
    ILogger<ProcessarMensagemRecebida> logger) : IProcessarMensagemRecebida
{
    public async Task ExecutarAsync(MensagemRecebida mensagem, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(mensagem.Texto))
        {
            // Áudio, imagem, figurinha...: o eco só sabe repetir texto.
            logger.LogInformation("Mensagem {Wamid} do tipo {Tipo} ignorada pelo eco", mensagem.Wamid, mensagem.Tipo);
            return;
        }

        // Responde pelo mesmo número da clínica que recebeu a mensagem.
        var wamidDaResposta = await whatsApp.EnviarTextoAsync(
            mensagem.PhoneNumberId, mensagem.Remetente, mensagem.Texto, cancellationToken);

        // Registrada para os webhooks de status (enviada, entregue, lida) encontrarem a mensagem pelo wamid.
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamidDaResposta, mensagem.Texto, relogio.GetUtcNow()));
        await contexto.SaveChangesAsync(cancellationToken);

        logger.LogInformation("Mensagem {Wamid} respondida em eco com {WamidDaResposta}", mensagem.Wamid, wamidDaResposta);
    }
}
