using System.Text.Json.Nodes;
using Atendente.Application.Mensageria;
using Atendente.Application.Tenancy;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure.WhatsApp.Webhook;

/// <summary>
/// Leva o que chegou no webhook para a clínica certa: mensagens de pacientes vão para a fila
/// com a ClinicaId, e status de entrega atualizam as mensagens daquela clínica.
/// </summary>
public sealed class ReceptorDoWebhook(
    ResolvedorDeClinica resolvedor,
    FilaDeEntrada fila,
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    IOptions<FilaOptions> opcoesDaFila,
    ILogger<ReceptorDoWebhook> logger)
{
    public async Task ReceberAsync(JsonNode? notificacao, CancellationToken cancellationToken)
    {
        // Um webhook pode trazer números de mais de uma clínica; cada número é resolvido uma vez só.
        var clinicas = new Dictionary<string, ClinicaDoNumero?>();

        await EnfileirarMensagensAsync(NotificacaoWebhook.ExtrairMensagens(notificacao), clinicas, cancellationToken);
        await AtualizarStatusAsync(NotificacaoWebhook.ExtrairStatus(notificacao), clinicas, cancellationToken);
    }

    private async Task EnfileirarMensagensAsync(
        IReadOnlyList<MensagemDoWebhook> mensagens,
        Dictionary<string, ClinicaDoNumero?> clinicas,
        CancellationToken cancellationToken)
    {
        var agora = relogio.GetUtcNow();
        var novas = 0;

        foreach (var mensagem in mensagens)
        {
            var clinica = await ResolverAsync(mensagem.PhoneNumberId, clinicas, cancellationToken);
            if (clinica is null)
            {
                continue;
            }

            if (!clinica.Ativa)
            {
                // Clínica suspensa não é atendida. A Meta recebe 200 do mesmo jeito, para não reenviar.
                logger.LogInformation(
                    "Mensagem {Wamid} ignorada: a clínica {ClinicaId} está suspensa", mensagem.Wamid, clinica.ClinicaId);
                continue;
            }

            var entrada = MensagemEntrada.Criar(
                clinica.ClinicaId, mensagem.Wamid, mensagem.Remetente, mensagem.Payload, agora, opcoesDaFila.Value.EsperaParaAgrupar);
            if (await fila.EnfileirarAsync(entrada, opcoesDaFila.Value.EsperaMaximaDoGrupo, cancellationToken))
            {
                novas++;
            }
            else
            {
                logger.LogInformation("Mensagem {Wamid} já estava na fila: reenvio da Meta ignorado", mensagem.Wamid);
            }
        }

        if (mensagens.Count > 0)
        {
            logger.LogInformation(
                "Webhook do WhatsApp recebido: {Mensagens} mensagens, {Novas} novas na fila", mensagens.Count, novas);
        }
    }

    private async Task AtualizarStatusAsync(
        IReadOnlyList<StatusDoWebhook> statusRecebidos,
        Dictionary<string, ClinicaDoNumero?> clinicas,
        CancellationToken cancellationToken)
    {
        foreach (var grupo in statusRecebidos.GroupBy(s => s.PhoneNumberId))
        {
            var clinica = await ResolverAsync(grupo.Key, clinicas, cancellationToken);
            if (clinica is null)
            {
                continue;
            }

            // Status de clínica suspensa também é gravado: é só o retrato do que já foi enviado.
            // Escopo próprio por clínica: o tenant de um escopo é definido uma vez e não muda.
            await using var escopo = escopos.CreateAsyncScope();
            escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(clinica.ClinicaId);
            var atualizarStatus = escopo.ServiceProvider.GetRequiredService<IAtualizarStatusMensagem>();

            foreach (var item in grupo)
            {
                await atualizarStatus.ExecutarAsync(item.Status, cancellationToken);
            }
        }
    }

    private async Task<ClinicaDoNumero?> ResolverAsync(
        string phoneNumberId, Dictionary<string, ClinicaDoNumero?> clinicas, CancellationToken cancellationToken)
    {
        if (!clinicas.TryGetValue(phoneNumberId, out var clinica))
        {
            clinica = await resolvedor.ResolverAsync(phoneNumberId, cancellationToken);
            clinicas[phoneNumberId] = clinica;

            if (clinica is null)
            {
                // Número que não é de nenhuma clínica cadastrada: nada a fazer além de avisar.
                logger.LogWarning("Webhook do número {PhoneNumberId} ignorado: nenhuma clínica usa esse número", phoneNumberId);
            }
        }

        return clinica;
    }
}
