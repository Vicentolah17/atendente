using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Atendente.Application;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Persistencia;
using Atendente.Application.Tenancy;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.WhatsApp.CloudApi;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Tenancy;

// O isolamento com as peças de verdade: AppDbContext da injeção de dependência, entidades reais,
// casos de uso e worker. Cada teste tem um banco só dele com duas clínicas, A e B.
// O mecanismo (filtro e interceptor) sozinho é testado em IsolamentoPorClinicaTests.
[Collection(ApiCollection.Nome)]
public class IsolamentoEntreClinicasTests(ApiComPostgresFactory postgres)
{
    private const string TokenDaB = "access-token-ficticio-da-clinica-b";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    // ---- Leitura ----

    [Fact]
    public async Task Consulta_ClinicaA_SoEnxergaAsPropriasMensagens()
    {
        var cenario = await CriarCenario();
        var daA = await RegistrarEnviada(cenario, cenario.ClinicaA);
        await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA);
        var mensagens = await Contexto(escopo).Mensagens.ToListAsync(Cancelamento);

        Assert.Equal(daA, Assert.Single(mensagens).Wamid);
    }

    [Fact]
    public async Task Consulta_WamidDaOutraClinica_NaoEncontra()
    {
        var cenario = await CriarCenario();
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA);

        Assert.Null(await Contexto(escopo).Mensagens.SingleOrDefaultAsync(m => m.Wamid == daB, Cancelamento));
    }

    [Fact]
    public async Task Consulta_FindPeloIdDaOutraClinica_NaoEncontra()
    {
        var cenario = await CriarCenario();
        var idDaB = await IdDa(cenario, cenario.ClinicaB, await RegistrarEnviada(cenario, cenario.ClinicaB));

        await using var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA);

        Assert.Null(await Contexto(escopo).Mensagens.FindAsync([idDaB], Cancelamento));
    }

    [Fact]
    public async Task Consulta_SemClinicaDefinida_LancaTenantNaoDefinido()
    {
        var cenario = await CriarCenario();
        await RegistrarEnviada(cenario, cenario.ClinicaA);

        await using var escopo = cenario.Fila.Servicos.CreateAsyncScope();

        await Assert.ThrowsAsync<TenantNaoDefinidoException>(() => Contexto(escopo).Mensagens.ToListAsync(Cancelamento));
    }

    // ---- Escrita ----

    [Fact]
    public async Task Gravar_SemClinicaDefinida_LancaENaoGrava()
    {
        var cenario = await CriarCenario();
        var wamid = NovoWamid();

        await using (var escopo = cenario.Fila.Servicos.CreateAsyncScope())
        {
            var contexto = Contexto(escopo);
            contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, "Oi", FilaDeTeste.Inicio));

            await Assert.ThrowsAsync<TenantNaoDefinidoException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        Assert.Empty(await TodasAsMensagens(cenario));
    }

    [Fact]
    public async Task Gravar_MensagemMarcadaComOutraClinica_LancaENaoGrava()
    {
        var cenario = await CriarCenario();

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            var contexto = (DbContext)Contexto(escopo);
            var mensagem = Mensagem.CriarTextoEnviado(NovoWamid(), "Oi", FilaDeTeste.Inicio);
            contexto.Add(mensagem);
            contexto.Entry(mensagem).Property(m => m.ClinicaId).CurrentValue = cenario.ClinicaB;

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        Assert.Empty(await TodasAsMensagens(cenario));
    }

    [Fact]
    public async Task Alterar_MensagemDaOutraClinica_LancaENaoAltera()
    {
        var cenario = await CriarCenario();
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            // Só chega à mensagem da B quem desliga o filtro de propósito; mesmo assim, não grava.
            var contexto = Contexto(escopo);
            var mensagem = await contexto.Mensagens.IgnoreQueryFilters().SingleAsync(m => m.Wamid == daB, Cancelamento);
            mensagem.AtualizarStatusEntrega(StatusEntrega.Lida, FilaDeTeste.Inicio, erro: null);

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        Assert.Equal(StatusEntrega.Aceita, (await Buscar(cenario, cenario.ClinicaB, daB)).StatusEntrega);
    }

    [Fact]
    public async Task Excluir_MensagemDaOutraClinica_LancaENaoExclui()
    {
        var cenario = await CriarCenario();
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            var contexto = Contexto(escopo);
            var mensagem = await contexto.Mensagens.IgnoreQueryFilters().SingleAsync(m => m.Wamid == daB, Cancelamento);
            contexto.Mensagens.Remove(mensagem);

            await Assert.ThrowsAsync<AcessoAOutraClinicaException>(() => contexto.SaveChangesAsync(Cancelamento));
        }

        Assert.NotNull(await Buscar(cenario, cenario.ClinicaB, daB));
    }

    [Fact]
    public async Task AlterarEmLote_ClinicaA_NaoMexeNasMensagensDaClinicaB()
    {
        // ExecuteUpdate não passa pelo SaveChanges (nem pelo interceptor), mas passa pelo filtro.
        var cenario = await CriarCenario();
        var daA = await RegistrarEnviada(cenario, cenario.ClinicaA);
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            var alteradas = await Contexto(escopo).Mensagens
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Conteudo, "alterado em lote"), Cancelamento);
            Assert.Equal(1, alteradas);
        }

        Assert.Equal("alterado em lote", (await Buscar(cenario, cenario.ClinicaA, daA)).Conteudo);
        Assert.Equal("Oi", (await Buscar(cenario, cenario.ClinicaB, daB)).Conteudo);
    }

    [Fact]
    public async Task ExcluirEmLote_ClinicaA_NaoApagaAsMensagensDaClinicaB()
    {
        var cenario = await CriarCenario();
        await RegistrarEnviada(cenario, cenario.ClinicaA);
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            await Contexto(escopo).Mensagens.ExecuteDeleteAsync(Cancelamento);
        }

        Assert.Equal(daB, Assert.Single(await TodasAsMensagens(cenario)).Wamid);
    }

    // ---- Casos de uso ----

    [Fact]
    public async Task AtualizarStatus_WamidDaOutraClinica_NaoAlteraAMensagem()
    {
        var cenario = await CriarCenario();
        var daB = await RegistrarEnviada(cenario, cenario.ClinicaB);

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            await escopo.ServiceProvider.GetRequiredService<IAtualizarStatusMensagem>()
                .ExecutarAsync(new StatusRecebido(daB, StatusEntrega.Lida, Erro: null), Cancelamento);
        }

        Assert.Equal(StatusEntrega.Aceita, (await Buscar(cenario, cenario.ClinicaB, daB)).StatusEntrega);
    }

    [Fact]
    public async Task Responder_PeloNumeroDaOutraClinica_NaoEnviaNemGrava()
    {
        var cenario = await CriarCenario();
        var mensagem = new MensagemRecebida(NovoWamid(), cenario.NumeroB, "5563900000001", "text", "Oi");

        await using (var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => escopo.ServiceProvider
                .GetRequiredService<IProcessarMensagemRecebida>().ExecutarAsync([mensagem], Cancelamento));
        }

        Assert.Empty(cenario.Meta.Envios);
        Assert.Empty(await TodasAsMensagens(cenario));
    }

    [Fact]
    public async Task Worker_MensagensDasDuasClinicas_CadaRespostaSaiPeloNumeroETokenDaSuaClinica()
    {
        var cenario = await CriarCenario();
        await cenario.Fila.EnfileirarAsync("Oi, sou da A", quando: FilaDeTeste.Inicio.AddMinutes(-1));
        await cenario.Fila.EnfileirarAsync("Oi, sou da B", clinicaId: cenario.ClinicaB, phoneNumberId: cenario.NumeroB);
        var processador = cenario.Fila.Servicos.GetRequiredService<ProcessadorDaFila>();

        await processador.ProcessarProximaAsync(Cancelamento);
        await processador.ProcessarProximaAsync(Cancelamento);

        Assert.Collection(
            cenario.Meta.Envios,
            daA =>
            {
                Assert.EndsWith($"/{WhatsApp.WebhookDeTeste.PhoneNumberId}/messages", daA.Url);
                Assert.Equal($"Bearer {ClinicasDeTeste.Token}", daA.Autorizacao);
            },
            daB =>
            {
                Assert.EndsWith($"/{cenario.NumeroB}/messages", daB.Url);
                Assert.Equal($"Bearer {TokenDaB}", daB.Autorizacao);
            });

        // Cada clínica guarda a mensagem do seu paciente e a resposta do agente; nada da outra.
        var daA = await MensagensDa(cenario, cenario.ClinicaA);
        var daB = await MensagensDa(cenario, cenario.ClinicaB);
        Assert.Equal(2, daA.Count);
        Assert.Equal(2, daB.Count);
        Assert.Contains(daA, m => m.Conteudo == "Oi, sou da A");
        Assert.Contains(daB, m => m.Conteudo == "Oi, sou da B");
        Assert.DoesNotContain(daA, m => m.Conteudo == "Oi, sou da B");
    }

    // ---- Apoio ----

    private sealed record Cenario(FilaDeTeste Fila, Guid ClinicaA, Guid ClinicaB, string NumeroB, MetaQueContaEnvios Meta);

    private async Task<Cenario> CriarCenario()
    {
        var meta = new MetaQueContaEnvios();
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            // O agente de verdade e o cliente de verdade da Cloud API; só a IA e a Meta são falsas.
            services.AddApplication();
            services.AddSingleton<ILlmClient>(new Agente.IaFalsa());
            services.AddHttpClient<IWhatsAppGateway, WhatsAppCloudApiClient>()
                .ConfigurePrimaryHttpMessageHandler(() => meta);
        });

        var numeroB = ClinicasDeTeste.NovoPhoneNumberId();
        var clinicaB = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, numeroB, TokenDaB);

        return new Cenario(fila, fila.ClinicaId, clinicaB, numeroB, meta);
    }

    private static IAppDbContext Contexto(AsyncServiceScope escopo) =>
        escopo.ServiceProvider.GetRequiredService<IAppDbContext>();

    private static async Task<string> RegistrarEnviada(Cenario cenario, Guid clinica)
    {
        var wamid = NovoWamid();
        await using var escopo = cenario.Fila.CriarEscopoDaClinica(clinica);
        var contexto = Contexto(escopo);
        contexto.Mensagens.Add(Mensagem.CriarTextoEnviado(wamid, "Oi", FilaDeTeste.Inicio));
        await contexto.SaveChangesAsync(Cancelamento);
        return wamid;
    }

    private static async Task<Mensagem> Buscar(Cenario cenario, Guid clinica, string wamid)
    {
        await using var escopo = cenario.Fila.CriarEscopoDaClinica(clinica);
        return await Contexto(escopo).Mensagens.SingleAsync(m => m.Wamid == wamid, Cancelamento);
    }

    private static async Task<Guid> IdDa(Cenario cenario, Guid clinica, string wamid) =>
        (await Buscar(cenario, clinica, wamid)).Id;

    private static async Task<List<Mensagem>> MensagensDa(Cenario cenario, Guid clinica)
    {
        await using var escopo = cenario.Fila.CriarEscopoDaClinica(clinica);
        return await Contexto(escopo).Mensagens.ToListAsync(Cancelamento);
    }

    // Visão do banco inteiro, sem filtro: só para o teste conferir o que de fato foi gravado.
    private static async Task<List<Mensagem>> TodasAsMensagens(Cenario cenario)
    {
        await using var escopo = cenario.Fila.CriarEscopoDaClinica(cenario.ClinicaA);
        return await Contexto(escopo).Mensagens.IgnoreQueryFilters().ToListAsync(Cancelamento);
    }

    private static string NovoWamid() => $"wamid.teste-{Guid.NewGuid():N}";

    /// <summary>Cloud API falsa que guarda todos os envios e devolve um wamid diferente para cada um.</summary>
    private sealed class MetaQueContaEnvios : HttpMessageHandler
    {
        private readonly ConcurrentQueue<(string Url, string? Autorizacao)> _envios = new();

        public IReadOnlyList<(string Url, string? Autorizacao)> Envios => [.. _envios];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            _envios.Enqueue((request.RequestUri!.ToString(), request.Headers.Authorization?.ToString()));

            var resposta = $$"""{"messaging_product":"whatsapp","messages":[{"id":"wamid.eco-{{_envios.Count}}"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(resposta, Encoding.UTF8, "application/json"),
            });
        }
    }
}
