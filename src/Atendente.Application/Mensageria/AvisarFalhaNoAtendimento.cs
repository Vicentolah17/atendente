using Atendente.Application.Agente;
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
/// uma mensagem fixa, sem IA, de que a resposta já vem. Se for a primeira mensagem que ele recebe,
/// o aviso de privacidade vai junto.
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

        // Existem quando as mensagens chegaram a ser gravadas antes da falha.
        var paciente = await banco.Pacientes.SingleOrDefaultAsync(p => p.Telefone == primeira.Remetente, CancellationToken.None);
        var conversa = paciente is null
            ? null
            : await banco.Conversas.SingleOrDefaultAsync(c => c.PacienteId == paciente.Id, CancellationToken.None);

        // Antes do envio: mesmo que a mensagem fixa não saia, a equipe fica com a conversa.
        if (conversa is { PodeTransferirParaHumano: true })
        {
            conversa.TransferirParaHumano(MotivoDoHandoff, agora, origem: OrigemHandoff.FalhaNoAtendimento);
            await banco.SaveChangesAsync(CancellationToken.None);
            logger.LogWarning("Conversa transferida para a equipe depois de falha no atendimento");
        }

        // Sem paciente gravado, não há como saber se ele já recebeu o aviso: vai de novo.
        var texto = paciente is { AceitouAvisoDePrivacidade: true }
            ? Texto
            : $"{Texto}\n\n{PromptBuilder.AvisoDePrivacidade(await banco.CarregarClinicaAtualAsync(CancellationToken.None))}";

        var wamid = await whatsApp.EnviarTextoAsync(primeira.PhoneNumberId, primeira.Remetente, texto, cancellationToken);

        // Fica na conversa, quando ela existe, para o histórico e a equipe saberem o que o paciente recebeu.
        banco.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, texto, relogio.GetUtcNow(), conversa));
        paciente?.AceitarAvisoDePrivacidade(agora);
        await banco.SaveChangesAsync(CancellationToken.None);
        await contador.RegistrarAsync(IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico), agora, CancellationToken.None);

        logger.LogWarning("Paciente recebeu a mensagem fixa de falha no atendimento: {Wamid}", wamid);
    }
}
