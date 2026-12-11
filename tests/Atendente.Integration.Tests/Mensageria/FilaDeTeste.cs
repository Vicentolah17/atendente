using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Atendente.Application;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
using Atendente.Application.Tenancy;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Atendente.Integration.Tests.Operacao;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Mensageria;

/// <summary>
/// Monta a Infrastructure apontando para um banco só do teste, com relógio e caso de uso falsos.
/// O parâmetro configurar permite trocar peças, como usar o caso de uso de verdade.
/// O banco já sai com uma clínica dona do número <see cref="WebhookDeTeste.PhoneNumberId"/>.
/// </summary>
internal sealed class FilaDeTeste
{
    public static readonly DateTimeOffset Inicio = new(2026, 12, 8, 14, 30, 0, TimeSpan.Zero);

    private FilaDeTeste(ServiceProvider servicos, RelogioDeTeste relogio, CasoDeUsoFalso casoDeUso, AlertasDeTeste alertas, Guid clinicaId)
    {
        Servicos = servicos;
        Alertas = alertas;
        ClinicaId = clinicaId;
        Relogio = relogio;
        CasoDeUso = casoDeUso;
    }

    public ServiceProvider Servicos { get; }

    public RelogioDeTeste Relogio { get; }

    public CasoDeUsoFalso CasoDeUso { get; }

    /// <summary>Os alertas ao operador disparados pelo código, guardados no lugar de enviados.</summary>
    public AlertasDeTeste Alertas { get; }

    public Guid ClinicaId { get; }

    public static async Task<FilaDeTeste> CriarAsync(
        ApiComPostgresFactory postgres,
        TimeProvider? relogioReal = null,
        Dictionary<string, string?>? configuracaoExtra = null,
        Action<IServiceCollection>? configurar = null)
    {
        var connectionString = await postgres.CriarBancoVazioAsync();

        var configuracao = new Dictionary<string, string?>
        {
            ["WhatsApp:VerifyToken"] = "verify-token-ficticio",
            ["WhatsApp:AppSecret"] = "app-secret-ficticio",
            ["WhatsApp:GraphApiVersion"] = "v26.0",
        };
        foreach (var (chave, valor) in configuracaoExtra ?? [])
        {
            configuracao[chave] = valor;
        }

        var relogio = new RelogioDeTeste(Inicio);
        var casoDeUso = new CasoDeUsoFalso();
        var alertas = new AlertasDeTeste();

        var services = new ServiceCollection().AddLogging();
        services.AddApplication();
        services.AddSingleton(relogioReal ?? relogio);
        services.AddSingleton<IProcessarMensagemRecebida>(casoDeUso);
        services.AddInfrastructure(
            new ConfigurationBuilder().AddInMemoryCollection(configuracao).Build(),
            connectionString);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IAlertasDoOperador>(alertas);
        configurar?.Invoke(services);

        var provider = services.BuildServiceProvider();
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(provider, WebhookDeTeste.PhoneNumberId);

        return new FilaDeTeste(provider, relogio, casoDeUso, alertas, clinicaId);
    }

    /// <summary>Escopo com uma clínica definida (a de teste, se nenhuma for dada), para ler e gravar dados dela.</summary>
    public AsyncServiceScope CriarEscopoDaClinica(Guid? clinicaId = null)
    {
        var escopo = Servicos.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(clinicaId ?? ClinicaId);
        return escopo;
    }

    /// <summary>
    /// Grava uma mensagem de texto como o webhook gravaria, com o payload no formato real.
    /// Sem clínica informada, vai para a clínica de teste, pelo número dela.
    /// Sem remetente informado, cada mensagem vem de um paciente diferente e é processada sozinha;
    /// para testar o agrupamento, passe o mesmo remetente e a espera.
    /// </summary>
    public async Task<string> EnfileirarAsync(
        string texto = "Oi",
        DateTimeOffset? quando = null,
        Guid? clinicaId = null,
        string phoneNumberId = WebhookDeTeste.PhoneNumberId,
        string? remetente = null,
        TimeSpan esperaParaAgrupar = default,
        TimeSpan? esperaMaxima = null)
    {
        var wamid = $"wamid.teste-{Guid.NewGuid():N}";
        remetente ??= NovoRemetente();
        var webhook = WebhookDeTeste.ComMensagensDoNumero(phoneNumberId, WebhookDeTeste.MensagemDeTexto(wamid, texto, remetente));
        var payload = Assert.Single(NotificacaoWebhook.ExtrairMensagens(JsonNode.Parse(webhook))).Payload;

        await using var escopo = Servicos.CreateAsyncScope();
        var fila = escopo.ServiceProvider.GetRequiredService<FilaDeEntrada>();
        var mensagem = MensagemEntrada.Criar(
            clinicaId ?? ClinicaId, wamid, remetente, payload, quando ?? Relogio.GetUtcNow(), esperaParaAgrupar);
        await fila.EnfileirarAsync(mensagem, esperaMaxima ?? TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

        return wamid;
    }

    /// <summary>Um wa_id fictício que nenhum outro teste usa.</summary>
    public static string NovoRemetente() =>
        "55639" + Random.Shared.NextInt64(10_000_000, 99_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public async Task<MensagemEntrada> BuscarAsync(string wamid)
    {
        await using var escopo = Servicos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return contexto.MensagensEntrada.Single(m => m.Wamid == wamid);
    }
}

internal sealed class RelogioDeTeste(DateTimeOffset inicio) : TimeProvider
{
    private DateTimeOffset _agora = inicio;

    public override DateTimeOffset GetUtcNow() => _agora;

    public void Avancar(TimeSpan tempo) => _agora += tempo;
}

/// <summary>
/// Faz o papel do caso de uso: guarda o que recebeu e, se mandado, falha.
/// </summary>
internal sealed class CasoDeUsoFalso : IProcessarMensagemRecebida
{
    public ConcurrentQueue<MensagemRecebida> Recebidas { get; } = new();

    public Exception? FalharCom { get; set; }

    /// <summary>Cada grupo recebido, para os testes de agrupamento.</summary>
    public ConcurrentQueue<IReadOnlyList<MensagemRecebida>> Grupos { get; } = new();

    public async Task ExecutarAsync(IReadOnlyList<MensagemRecebida> mensagens, CancellationToken cancellationToken)
    {
        Grupos.Enqueue(mensagens);
        foreach (var mensagem in mensagens)
        {
            Recebidas.Enqueue(mensagem);
        }

        // Uma pausa curta deixa o teste de concorrência mais realista: o worker segura a mensagem por um tempo.
        await Task.Delay(TimeSpan.FromMilliseconds(5), cancellationToken);

        if (FalharCom is not null)
        {
            throw FalharCom;
        }
    }
}
