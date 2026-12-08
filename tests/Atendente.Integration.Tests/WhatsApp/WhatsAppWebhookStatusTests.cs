using System.Net;
using Atendente.Application.Persistencia;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.WhatsApp;

// Pelo HTTP, como a Meta faria: o webhook de status chega e a mensagem enviada é atualizada.
[Collection(ApiCollection.Nome)]
public class WhatsAppWebhookStatusTests(ApiComPostgresFactory api)
{
    [Theory]
    [InlineData("sent", StatusEntrega.Enviada)]
    [InlineData("delivered", StatusEntrega.Entregue)]
    [InlineData("read", StatusEntrega.Lida)]
    public async Task Receber_StatusDeEntrega_AtualizaAMensagemEnviada(string statusDaMeta, StatusEntrega esperado)
    {
        var wamid = await RegistrarEnviada();

        var resposta = await Enviar(WebhookDeTeste.ComStatusDeEntrega(wamid, statusDaMeta));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(esperado, (await Buscar(wamid)).StatusEntrega);
    }

    [Fact]
    public async Task Receber_StatusFailed_GravaCodigoTituloEDetalheDoErro()
    {
        var wamid = await RegistrarEnviada();
        var erros = """[{"code":131026,"title":"Message undeliverable","message":"Message undeliverable","error_data":{"details":"Detalhe fictício"}}]""";

        await Enviar(WebhookDeTeste.ComStatus(WebhookDeTeste.StatusDeEntrega(wamid, "failed", erros)));

        var mensagem = await Buscar(wamid);
        Assert.Equal(StatusEntrega.Falhou, mensagem.StatusEntrega);
        Assert.Equal("131026 Message undeliverable Detalhe fictício", mensagem.ErroEntrega);
    }

    [Fact]
    public async Task Receber_VariosStatusNoMesmoWebhookForaDeOrdem_FicaComOMaisAvancado()
    {
        var wamid = await RegistrarEnviada();

        await Enviar(WebhookDeTeste.ComStatus(
            WebhookDeTeste.StatusDeEntrega(wamid, "read"),
            WebhookDeTeste.StatusDeEntrega(wamid, "sent"),
            WebhookDeTeste.StatusDeEntrega(wamid, "delivered")));

        Assert.Equal(StatusEntrega.Lida, (await Buscar(wamid)).StatusEntrega);
    }

    [Fact]
    public async Task Receber_StatusDeNumeroSemClinica_Retorna200SemAtualizar()
    {
        var wamid = await RegistrarEnviada();

        var resposta = await Enviar(WebhookDeTeste.ComStatusDoNumero(
            ClinicasDeTeste.NovoPhoneNumberId(), WebhookDeTeste.StatusDeEntrega(wamid, "read")));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(StatusEntrega.Aceita, (await Buscar(wamid)).StatusEntrega);
    }

    [Fact]
    public async Task Receber_StatusPeloNumeroDeOutraClinica_NaoAtualizaAMensagem()
    {
        var wamid = await RegistrarEnviada();
        var outroNumero = ClinicasDeTeste.NovoPhoneNumberId();
        await ClinicasDeTeste.CadastrarAsync(api.Services, outroNumero);

        await Enviar(WebhookDeTeste.ComStatusDoNumero(outroNumero, WebhookDeTeste.StatusDeEntrega(wamid, "read")));

        Assert.Equal(StatusEntrega.Aceita, (await Buscar(wamid)).StatusEntrega);
    }

    [Fact]
    public async Task Receber_StatusDeMensagemQueNaoEnviamos_Retorna200()
    {
        var resposta = await Enviar(WebhookDeTeste.ComStatusDeEntrega($"wamid.desconhecido-{Guid.NewGuid():N}"));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    private async Task<HttpResponseMessage> Enviar(string corpo)
    {
        using var client = api.CreateClient();
        return await WebhookDeTeste.EnviarAsync(client, corpo, WebhookDeTeste.Assinar(corpo));
    }

    private async Task<string> RegistrarEnviada()
    {
        var wamid = $"wamid.resposta-{Guid.NewGuid():N}";
        await using var escopo = api.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, "Oi", DateTimeOffset.UtcNow));
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        return wamid;
    }

    private async Task<Mensagem> Buscar(string wamid)
    {
        await using var escopo = api.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens
            .SingleAsync(m => m.Wamid == wamid, TestContext.Current.CancellationToken);
    }
}
