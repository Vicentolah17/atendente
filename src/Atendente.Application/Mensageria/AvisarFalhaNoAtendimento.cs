using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Mensageria;

/// <summary>
/// Quando o atendimento falha de vez: a conversa vai para a equipe (handoff) e o paciente recebe
/// uma mensagem fixa, sem IA, de que a resposta já vem.
/// </summary>
public sealed class AvisarFalhaNoAtendimento(
    IAppDbContext banco,
    IWhatsAppGateway whatsApp,
    ContadorDeUso contador,
    TimeProvider relogio,
    ILogger<AvisarFalhaNoAtendimento> logger) : IAvisarFalhaNoAtendimento
{
    public const string Texto = "Recebemos sua mensagem! Tivemos uma instabilidade para responder agora, mas a resposta já vem.";

    public const string MotivoDoHandoff = "O agente não conseguiu responder por uma falha técnica.";

    public async Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        ArgumentOutOfRangeException.ThrowIfZero(mensagens.Count, nameof(mensagens));
        var primeira = mensagens[0];
        var agora = relogio.GetUtcNow();

        // Existe quando as mensagens chegaram a ser gravadas antes da falha.
        var conversa = await banco.Conversas
            .Where(c => banco.Pacientes.Any(p => p.Id == c.PacienteId && p.Telefone == primeira.Remetente))
            .SingleOrDefaultAsync(CancellationToken.None);

        // Antes do envio: mesmo que a mensagem fixa não saia, a equipe fica com a conversa.
        if (conversa is { PodeTransferirParaHumano: true })
        {
            conversa.TransferirParaHumano(MotivoDoHandoff, agora, origem: OrigemHandoff.FalhaNoAtendimento);
            await banco.SaveChangesAsync(CancellationToken.None);
            logger.LogWarning("Conversa transferida para a equipe depois de falha no atendimento");
        }

        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, Texto, cancellationToken);

        // Fica na conversa, quando ela existe, para o histórico e a equipe saberem o que o paciente recebeu.
        banco.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, Texto, relogio.GetUtcNow(), conversa));
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogWarning("Paciente recebeu a mensagem fixa de falha no atendimento: {Wamid}", wamid);
    }
}
