using System.Text.Json.Nodes;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.WhatsApp.Webhook;

namespace Atendente.Integration.Tests.WhatsApp;

public class NotificacaoWebhookTests
{
    [Fact]
    public void ExtrairMensagens_UmaMensagemDeTexto_DevolveOWamid()
    {
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"));

        var mensagens = NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook));

        var mensagem = Assert.Single(mensagens);
        Assert.Equal("wamid.ficticio-0001", mensagem.Wamid);
    }

    [Fact]
    public void ExtrairMensagens_UmaMensagemDeTexto_PayloadLevaMetadataContatoEAMensagem()
    {
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001", "Bom dia"));

        var payload = JsonNode.Parse(Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook))).Payload)!;

        Assert.Equal(WebhookDeTeste.PhoneNumberId, payload["metadata"]!["phone_number_id"]!.GetValue<string>());
        Assert.Equal("Paciente Ficticio", payload["contacts"]![0]!["profile"]!["name"]!.GetValue<string>());
        Assert.Equal("Bom dia", Assert.Single(payload["messages"]!.AsArray())!["text"]!["body"]!.GetValue<string>());
    }

    [Fact]
    public void ExtrairMensagens_VariasMensagensNoMesmoWebhook_CadaPayloadLevaSoASua()
    {
        var webhook = WebhookDeTeste.ComMensagens(
            WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"),
            WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0002"));

        var mensagens = NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook));

        Assert.Equal(["wamid.ficticio-0001", "wamid.ficticio-0002"], mensagens.Select(m => m.Wamid));
        Assert.All(mensagens, m =>
        {
            var dentroDoPayload = Assert.Single(JsonNode.Parse(m.Payload)!["messages"]!.AsArray());
            Assert.Equal(m.Wamid, dentroDoPayload!["id"]!.GetValue<string>());
        });
    }

    [Fact]
    public void ExtrairMensagens_VariasEntries_JuntaAsMensagensDeTodas()
    {
        var primeira = JsonNode.Parse(WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001")))!;
        var segunda = JsonNode.Parse(WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0002")))!;
        primeira["entry"]!.AsArray().Add(segunda["entry"]![0]!.DeepClone());

        var mensagens = NotificacaoWebhook.ExtrairMensagens(primeira);

        Assert.Equal(["wamid.ficticio-0001", "wamid.ficticio-0002"], mensagens.Select(m => m.Wamid));
    }

    [Fact]
    public void ExtrairMensagens_SoStatusDeEntrega_NaoDevolveNada()
    {
        var webhook = WebhookDeTeste.ComStatusDeEntrega("wamid.ficticio-0001");

        Assert.Empty(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook)));
    }

    [Fact]
    public void ExtrairMensagens_UmaMensagemDeTexto_TrazQuemMandou()
    {
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001", remetente: "5563900000077"));

        Assert.Equal("5563900000077", Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook))).Remetente);
    }

    [Fact]
    public void ExtrairMensagens_MensagemSemFrom_EhIgnorada()
    {
        var webhook = WebhookDeTeste.ComMensagens(
            """{"id":"wamid.sem-from","type":"text","text":{"body":"sem remetente"}}""",
            WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"));

        var mensagem = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook)));
        Assert.Equal("wamid.ficticio-0001", mensagem.Wamid);
    }

    [Fact]
    public void ExtrairMensagens_MensagemSemId_EhIgnorada()
    {
        var webhook = WebhookDeTeste.ComMensagens(
            """{"from":"5563900000001","type":"text","text":{"body":"sem id"}}""",
            WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"));

        var mensagem = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook)));
        Assert.Equal("wamid.ficticio-0001", mensagem.Wamid);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"object":"whatsapp_business_account","entry":[]}""")]
    [InlineData("""{"object":"whatsapp_business_account","entry":"nao-e-lista"}""")]
    [InlineData("""{"entry":[{"changes":[{"field":"account_update","value":{"messages":[{"id":"wamid.x"}]}}]}]}""")]
    public void ExtrairMensagens_SemMensagensRecebidas_DevolveListaVazia(string json)
    {
        Assert.Empty(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(json)));
    }

    [Fact]
    public void LerMensagem_ItemDaFilaDeTexto_TraduzParaMensagemRecebida()
    {
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001", "Bom dia"));
        var payload = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook))).Payload;

        var mensagem = NotificacaoWebhook.LerMensagem(payload);

        Assert.Equal("wamid.ficticio-0001", mensagem.Wamid);
        Assert.Equal(WebhookDeTeste.PhoneNumberId, mensagem.PhoneNumberId);
        Assert.Equal("5563900000001", mensagem.Remetente);
        Assert.Equal("text", mensagem.Tipo);
        Assert.Equal("Bom dia", mensagem.Texto);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765200000), mensagem.EnviadaEm);
    }

    [Theory]
    [InlineData("""{"metadata":{"phone_number_id":"123"},"messages":[{"from":"5563900000001","id":"wamid.x","type":"text","text":{"body":"Oi"}}]}""")]
    [InlineData("""{"metadata":{"phone_number_id":"123"},"messages":[{"from":"5563900000001","id":"wamid.x","timestamp":"ontem","type":"text","text":{"body":"Oi"}}]}""")]
    public void LerMensagem_SemHorarioValido_DeixaEnviadaEmVazio(string payload)
    {
        Assert.Null(NotificacaoWebhook.LerMensagem(payload).EnviadaEm);
    }

    [Fact]
    public void LerMensagem_MensagemDeAudio_TrazTipoSemTexto()
    {
        var webhook = WebhookDeTeste.ComMensagens(
            """{"from":"5563900000001","id":"wamid.ficticio-0001","timestamp":"1765200000","type":"audio","audio":{"id":"midia-ficticia"}}""");
        var payload = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook))).Payload;

        var mensagem = NotificacaoWebhook.LerMensagem(payload);

        Assert.Equal("audio", mensagem.Tipo);
        Assert.Null(mensagem.Texto);
    }

    [Theory]
    [InlineData("""{"metadata":{"phone_number_id":"1"},"messages":[{"id":"w","type":"text"}]}""", "messages[0].from")]
    [InlineData("""{"metadata":{"phone_number_id":"1"},"messages":[{"from":"5563900000001","type":"text"}]}""", "messages[0].id")]
    [InlineData("""{"messages":[{"id":"w","from":"5563900000001","type":"text"}]}""", "metadata.phone_number_id")]
    [InlineData("""{"metadata":{"phone_number_id":"1"},"messages":[]}""", "messages[0].type")]
    public void LerMensagem_CampoObrigatorioAusente_LancaFormatExceptionComONomeDoCampo(string payload, string campo)
    {
        var erro = Assert.Throws<FormatException>(() => NotificacaoWebhook.LerMensagem(payload));

        Assert.Contains(campo, erro.Message);
    }

    [Theory]
    [InlineData("sent", StatusEntrega.Enviada)]
    [InlineData("delivered", StatusEntrega.Entregue)]
    [InlineData("read", StatusEntrega.Lida)]
    [InlineData("failed", StatusEntrega.Falhou)]
    public void ExtrairStatus_StatusConhecido_TraduzParaStatusEntrega(string statusDaMeta, StatusEntrega esperado)
    {
        var webhook = WebhookDeTeste.ComStatusDeEntrega("wamid.ficticio-0001", statusDaMeta);

        var status = Assert.Single(NotificacaoWebhook.ExtrairStatus(JsonNode.Parse(webhook)));

        Assert.Equal(WebhookDeTeste.PhoneNumberId, status.PhoneNumberId);
        Assert.Equal("wamid.ficticio-0001", status.Status.Wamid);
        Assert.Equal(esperado, status.Status.Status);
    }

    [Fact]
    public void ExtrairMensagens_MensagemDeTexto_TrazOPhoneNumberIdDoMetadata()
    {
        var webhook = WebhookDeTeste.ComMensagensDoNumero("543210987654321", WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"));

        var mensagem = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook)));

        Assert.Equal("543210987654321", mensagem.PhoneNumberId);
    }

    [Fact]
    public void ExtrairMensagens_SemPhoneNumberId_IgnoraAMensagem()
    {
        var webhook = JsonNode.Parse(WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001")))!;
        webhook["entry"]![0]!["changes"]![0]!["value"]!.AsObject().Remove("metadata");

        Assert.Empty(NotificacaoWebhook.ExtrairMensagens(webhook));
    }

    [Fact]
    public void ExtrairStatus_SemPhoneNumberId_IgnoraOStatus()
    {
        var webhook = JsonNode.Parse(WebhookDeTeste.ComStatusDeEntrega("wamid.ficticio-0001"))!;
        webhook["entry"]![0]!["changes"]![0]!["value"]!.AsObject().Remove("metadata");

        Assert.Empty(NotificacaoWebhook.ExtrairStatus(webhook));
    }

    [Fact]
    public void ExtrairStatus_StatusDesconhecido_EhIgnorado()
    {
        var webhook = WebhookDeTeste.ComStatusDeEntrega("wamid.ficticio-0001", "status-que-nao-existe");

        Assert.Empty(NotificacaoWebhook.ExtrairStatus(JsonNode.Parse(webhook)));
    }

    [Fact]
    public void ExtrairStatus_FailedSemErros_TrazErroNulo()
    {
        var webhook = WebhookDeTeste.ComStatusDeEntrega("wamid.ficticio-0001", "failed");

        Assert.Null(Assert.Single(NotificacaoWebhook.ExtrairStatus(JsonNode.Parse(webhook))).Status.Erro);
    }

    [Fact]
    public void ExtrairStatus_WebhookDeMensagem_NaoDevolveStatus()
    {
        var webhook = WebhookDeTeste.ComMensagens(WebhookDeTeste.MensagemDeTexto("wamid.ficticio-0001"));

        Assert.Empty(NotificacaoWebhook.ExtrairStatus(JsonNode.Parse(webhook)));
    }
}
