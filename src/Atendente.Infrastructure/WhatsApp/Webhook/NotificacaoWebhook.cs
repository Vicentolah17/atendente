using System.Text.Json;
using System.Text.Json.Nodes;
using Atendente.Application.Mensageria;
using Atendente.Domain.Mensageria;

namespace Atendente.Infrastructure.WhatsApp.Webhook;

/// <summary>
/// Mensagem tirada de um webhook: o wamid e o JSON que vai para a fila.
/// </summary>
public sealed record MensagemDoWebhook(string Wamid, string Payload);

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
    /// </summary>
    public static IReadOnlyList<MensagemDoWebhook> ExtrairMensagens(JsonNode? notificacao)
    {
        var mensagens = new List<MensagemDoWebhook>();

        foreach (var value in Values(notificacao))
        {
            foreach (var mensagem in Itens(value[CampoMensagens]))
            {
                var wamid = LerTexto(mensagem?["id"]);
                if (!string.IsNullOrWhiteSpace(wamid))
                {
                    mensagens.Add(new MensagemDoWebhook(wamid, RecortarValue(value, mensagem!)));
                }
            }
        }

        return mensagens;
    }

    /// <summary>
    /// Status de entrega das mensagens que enviamos: sent, delivered, read e failed.
    /// Outros valores que a Meta venha a mandar são ignorados.
    /// </summary>
    public static IReadOnlyList<StatusRecebido> ExtrairStatus(JsonNode? notificacao)
    {
        var lista = new List<StatusRecebido>();

        foreach (var value in Values(notificacao))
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
                    lista.Add(new StatusRecebido(wamid, status.Value, erro));
                }
            }
        }

        return lista;
    }

    // Só as changes do campo "messages": é nele que a Meta manda mensagens e status.
    private static IEnumerable<JsonObject> Values(JsonNode? notificacao) =>
        from entry in Itens(notificacao?["entry"])
        from change in Itens(entry?["changes"])
        where LerTexto(change?["field"]) == CampoMensagens && change?["value"] is JsonObject
        select (JsonObject)change!["value"]!;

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
