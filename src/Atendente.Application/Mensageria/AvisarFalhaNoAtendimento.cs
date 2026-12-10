using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Atendente.Application.Mensageria;

/// <summary>
/// Manda ao paciente uma mensagem fixa, sem IA, quando o atendimento falhou de vez.
/// </summary>
public sealed class AvisarFalhaNoAtendimento(
    IAppDbContext banco,
    IWhatsAppGateway whatsApp,
    ContadorDeUso contador,
    TimeProvider relogio,
    ILogger<AvisarFalhaNoAtendimento> logger) : IAvisarFalhaNoAtendimento
{
    public const string Texto = "Recebemos sua mensagem! Tivemos uma instabilidade para responder agora, mas a resposta já vem.";

    public async Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mensagens);
        ArgumentOutOfRangeException.ThrowIfZero(mensagens.Count, nameof(mensagens));
        var primeira = mensagens[0];

        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, Texto, cancellationToken);

        // Fica na conversa, quando ela existe, para o histórico e a equipe saberem o que o paciente recebeu.
        var conversa = await banco.Conversas
            .Where(c => banco.Pacientes.Any(p => p.Id == c.PacienteId && p.Telefone == primeira.Remetente))
            .SingleOrDefaultAsync(CancellationToken.None);
        var agora = relogio.GetUtcNow();
        banco.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, Texto, agora, conversa));
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogWarning("Paciente recebeu a mensagem fixa de falha no atendimento: {Wamid}", wamid);
    }
}
