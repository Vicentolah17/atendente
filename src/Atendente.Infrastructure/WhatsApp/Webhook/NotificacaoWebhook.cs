using System.Text.Json;
using System.Text.Json.Nodes;
using Atendente.Application.Mensageria;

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

    /// <summary>
    /// Traduz um item da fila (o "value" com uma mensagem só, gravado pelo webhook) para a Application.
    /// </summary>
    /// <exception cref="FormatException">Falta algum campo de que o atendimento precisa.</exception>
    public static MensagemRecebida LerMensagem(string payload)
    {
        var value = JsonNode.Parse(payload);
        var mensagem = Itens(value?[CampoMensagens]).FirstOrDefault();

        var tipo = Obrigatorio(LerTexto(mensagem?["type"]), "messages[0].type");
        var texto = tipo == "text" ? LerTexto(mensagem?["text"]?["body"]) : null;

        return new MensagemRecebida(
            Wamid: Obrigatorio(LerTexto(mensagem?["id"]), "messages[0].id"),
            PhoneNumberId: Obrigatorio(LerTexto(value?["metadata"]?["phone_number_id"]), "metadata.phone_number_id"),
            Remetente: Obrigatorio(LerTexto(mensagem?["from"]), "messages[0].from"),
            Tipo: tipo,
            Texto: texto);
    }

    private static string Obrigatorio(string? valor, string campo) =>
        string.IsNullOrWhiteSpace(valor) ? throw new FormatException($"Payload sem o campo {campo}.") : valor;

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
