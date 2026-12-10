using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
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
    ContadorDeUso contador,
    ILogger<ProcessarMensagemRecebida> logger) : IProcessarMensagemRecebida
{
    public async Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfZero(mensagens.Count, nameof(mensagens));
        var primeira = mensagens[0];
        if (mensagens.Any(m => m.Remetente != primeira.Remetente || m.PhoneNumberId != primeira.PhoneNumberId))
        {
            throw new ArgumentException("Um grupo só pode ter mensagens de um remetente para um número.", nameof(mensagens));
        }

        // Áudio, imagem, figurinha...: o eco só sabe repetir texto.
        var textos = mensagens.Where(m => !string.IsNullOrWhiteSpace(m.Texto)).Select(m => m.Texto!).ToList();
        var recebidas = IncrementoDeUso.DeMensagensRecebidas(mensagens.Count);
        if (textos.Count == 0)
        {
            await contador.RegistrarAsync(recebidas, relogio.GetUtcNow(), cancellationToken);
            logger.LogInformation("Grupo de {Quantidade} mensagens sem texto ignorado pelo eco", mensagens.Count);
            return;
        }

        // Uma resposta para o grupo inteiro, pelo mesmo número da clínica que recebeu.
        var texto = string.Join("\n", textos);
        var wamidDaResposta = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, texto, cancellationToken);

        // Registrada para os webhooks de status (enviada, entregue, lida) encontrarem a mensagem pelo wamid.
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamidDaResposta, texto, relogio.GetUtcNow()));
        await contexto.SaveChangesAsync(cancellationToken);

        // Só depois do envio: se ele falhar, o grupo volta para a fila e seria contado de novo.
        // Resposta livre dentro da janela de 24 horas é da categoria serviço.
        await contador.RegistrarAsync(
            recebidas + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), relogio.GetUtcNow(), cancellationToken);

        logger.LogInformation(
            "Grupo de {Quantidade} mensagens respondido em eco com {WamidDaResposta}", mensagens.Count, wamidDaResposta);
    }
}
