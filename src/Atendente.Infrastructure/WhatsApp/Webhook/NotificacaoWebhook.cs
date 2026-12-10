using System.Text.Json;
using System.Text.Json.Nodes;
using Atendente.Application.Mensageria;
using Atendente.Domain.Mensageria;

namespace Atendente.Infrastructure.WhatsApp.Webhook;

/// <summary>
/// Mensagem tirada de um webhook: o número da clínica que recebeu, o wamid, quem mandou (wa_id)
/// e o JSON que vai para a fila.
/// </summary>
public sealed record MensagemDoWebhook(string PhoneNumberId, string Wamid, string Remetente, string Payload);

/// <summary>Status de entrega e o número da clínica que enviou a mensagem.</summary>
public sealed record StatusDoWebhook(string PhoneNumberId, StatusRecebido Status);

/// <summary>
/// Lê o webhook da Meta: entry[] → changes[] → value → messages[] ou statuses[].
/// Um mesmo webhook pode trazer vários itens: mensagens de pacientes viram itens da fila,
/// e status de entrega atualizam as mensagens que enviamos.
/// </summary>
public static class NotificacaoWebhook
{
    private const string CampoMensagens = "messages";
    private const string CampoStatus = "statuses";

    /// <summary>
    /// Para cada mensagem, devolve o "value" original com só aquela mensagem dentro.
    /// Assim o worker recebe junto o metadata (phone_number_id) e o contato de quem mandou.
    /// Webhooks de status de entrega trazem value.statuses, não messages, e ficam de fora.
    /// Sem metadata.phone_number_id não há como saber a clínica, e sem from não há para quem responder:
    /// nos dois casos a mensagem fica de fora.
    /// </summary>
    public static IReadOnlyList<MensagemDoWebhook> ExtrairMensagens(JsonNode? notificacao)
    {
        var mensagens = new List<MensagemDoWebhook>();

        foreach (var (phoneNumberId, value) in Values(notificacao))
        {
            foreach (var mensagem in Itens(value[CampoMensagens]))
            {
                var wamid = LerTexto(mensagem?["id"]);
                var remetente = LerTexto(mensagem?["from"]);
                if (!string.IsNullOrWhiteSpace(wamid) && !string.IsNullOrWhiteSpace(remetente))
                {
                    mensagens.Add(new MensagemDoWebhook(phoneNumberId, wamid, remetente, RecortarValue(value, mensagem!)));
                }
            }
        }

        return mensagens;
    }

    /// <summary>
    /// Status de entrega das mensagens que enviamos: sent, delivered, read e failed.
    /// Outros valores que a Meta venha a mandar são ignorados.
    /// </summary>
    public static IReadOnlyList<StatusDoWebhook> ExtrairStatus(JsonNode? notificacao)
    {
        var lista = new List<StatusDoWebhook>();

        foreach (var (phoneNumberId, value) in Values(notificacao))
        {
            foreach (var item in Itens(value[CampoStatus]))
            {
                var wamid = LerTexto(item?["id"]);
                StatusEntrega? status = LerTexto(item?["status"]) switch
                {
                    "sent" => StatusEntrega.Enviada,
                    "delivered" => StatusEntrega.Entregue,
                    "read" => StatusEntrega.Lida,
                    "failed" => StatusEntrega.Falhou,
                    _ => null,
                };

                if (!string.IsNullOrWhiteSpace(wamid) && status is not null)
                {
                    var erro = status == StatusEntrega.Falhou ? DescreverErro(item?["errors"]) : null;
                    lista.Add(new StatusDoWebhook(phoneNumberId, new StatusRecebido(wamid, status.Value, erro)));
                }
            }
        }

        return lista;
    }

    // Só as changes do campo "messages": é nele que a Meta manda mensagens e status.
    // Junto vai o phone_number_id do metadata, que diz de qual clínica é o número.
    private static IEnumerable<(string PhoneNumberId, JsonObject Value)> Values(JsonNode? notificacao) =>
        from entry in Itens(notificacao?["entry"])
        from change in Itens(entry?["changes"])
        where LerTexto(change?["field"]) == CampoMensagens && change?["value"] is JsonObject
        let value = (JsonObject)change!["value"]!
        let phoneNumberId = LerTexto(value["metadata"]?["phone_number_id"])
        where !string.IsNullOrWhiteSpace(phoneNumberId)
        select (phoneNumberId!, value);

    // Junta código, título e detalhe do primeiro erro que a Meta informou.
    private static string? DescreverErro(JsonNode? erros)
    {
        var erro = Itens(erros).FirstOrDefault();
        if (erro is null)
        {
            return null;
        }

        var partes = new[]
        {
            erro["code"]?.GetValueKind() == JsonValueKind.Number ? erro["code"]!.GetValue<int>().ToString(System.Globalization.CultureInfo.InvariantCulture) : null,
            LerTexto(erro["title"]),
            LerTexto(erro["error_data"]?["details"]),
        };

        var descricao = string.Join(" ", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        return descricao.Length == 0 ? null : descricao;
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
            Texto: texto,
            EnviadaEm: LerInstante(mensagem?["timestamp"]));
    }

    // A Meta manda o horário como texto com os segundos desde 1970 (Unix, UTC).
    private static DateTimeOffset? LerInstante(JsonNode? no) =>
        long.TryParse(LerTexto(no), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var segundos)
            ? DateTimeOffset.FromUnixTimeSeconds(segundos)
            : null;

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
