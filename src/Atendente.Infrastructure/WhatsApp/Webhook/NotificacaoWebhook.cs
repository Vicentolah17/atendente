using System.Text.Json;
using System.Text.Json.Nodes;

namespace Atendente.Infrastructure.WhatsApp.Webhook;

/// <summary>
/// Mensagem tirada de um webhook: o wamid e o JSON que vai para a fila.
/// </summary>
public sealed record MensagemDoWebhook(string Wamid, string Payload);

/// <summary>
/// Lê o webhook da Meta: entry[] → changes[] → value → messages[].
/// Um mesmo webhook pode trazer várias mensagens, e cada uma vira um item da fila.
/// </summary>
public static class NotificacaoWebhook
{
    private const string CampoMensagens = "messages";

    /// <summary>
    /// Para cada mensagem, devolve o "value" original com só aquela mensagem dentro.
    /// Assim o worker recebe junto o metadata (phone_number_id) e o contato de quem mandou.
    /// Webhooks de status de entrega trazem value.statuses, não messages, e ficam de fora.
    /// </summary>
    public static IReadOnlyList<MensagemDoWebhook> ExtrairMensagens(JsonNode? notificacao)
    {
        var mensagens = new List<MensagemDoWebhook>();

        foreach (var entry in Itens(notificacao?["entry"]))
        {
            foreach (var change in Itens(entry?["changes"]))
            {
                if (LerTexto(change?["field"]) != CampoMensagens || change?["value"] is not JsonObject value)
                {
                    continue;
                }

                foreach (var mensagem in Itens(value[CampoMensagens]))
                {
                    var wamid = LerTexto(mensagem?["id"]);
                    if (!string.IsNullOrWhiteSpace(wamid))
                    {
                        mensagens.Add(new MensagemDoWebhook(wamid, RecortarValue(value, mensagem!)));
                    }
                }
            }
        }

        return mensagens;
    }

    // Tolerante a formato inesperado: o que não for lista vira lista vazia.
    private static IEnumerable<JsonNode?> Itens(JsonNode? no) => no as JsonArray ?? [];

    private static string? LerTexto(JsonNode? no) =>
        no?.GetValueKind() == JsonValueKind.String ? no.GetValue<string>() : null;

    private static string RecortarValue(JsonObject value, JsonNode mensagem)
    {
        var recorte = value.DeepClone().AsObject();
        recorte[CampoMensagens] = new JsonArray(mensagem.DeepClone());

        return recorte.ToJsonString();
    }
}
