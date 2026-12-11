using Atendente.Application.Acesso;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Infrastructure.Acesso;
using Atendente.Infrastructure.Conversas;
using Atendente.Infrastructure.Ia;
using Atendente.Infrastructure.Ia.Anthropic;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.Operacao;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Persistencia.Seed;
using Atendente.Infrastructure.Persistencia.Tenancy;
using Atendente.Infrastructure.Privacidade;
using Atendente.Infrastructure.Recepcao;
using Atendente.Infrastructure.Uso;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Infrastructure.WhatsApp.CloudApi;
using Atendente.Infrastructure.WhatsApp.Webhook;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Pasta onde o Data Protection guarda as chaves. Vazio: o padrão do sistema operacional.</summary>
    public const string ChaveDiretorioDasChaves = "DataProtection:DiretorioDasChaves";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringPostgres)
    {
        services.AddDbContext<AppDbContext>(opcoes => opcoes
            .UseNpgsql(connectionStringPostgres)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new IsolamentoPorClinicaInterceptor()));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<FilaDeEntrada>();

        services.AddOptions<PrecosDaIaOptions>()
            .Bind(configuration.GetSection(PrecosDaIaOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PrecosDaIaOptions>, PrecosDaIaOptionsValidator>();
        services.AddSingleton<ITabelaDePrecosDaIa, TabelaDePrecosDaIa>();
        services.AddScoped<IRegistroDeUso, RegistroDeUso>();
        services.AddScoped<IFilaDeEntrada>(servicos => servicos.GetRequiredService<FilaDeEntrada>());

        // Só a Api, no ambiente Development, chama o seed. A seção "Seed" é opcional.
        services.AddOptions<SeedOptions>().Bind(configuration.GetSection(SeedOptions.Secao));
        services.AddScoped<SeedDeDesenvolvimento>();

        // Senhas da API administrativa e o primeiro Admin, criado na inicialização.
        services.AddSingleton<IHashDeSenha, HashDeSenha>();
        services.AddOptions<AdminInicialOptions>().Bind(configuration.GetSection(AdminInicialOptions.Secao));
        services.AddScoped<GarantirAdminInicial>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<FilaOptions>()
            .Bind(configuration.GetSection(FilaOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FilaOptions>, FilaOptionsValidator>();
        services.AddSingleton<ProcessadorDaFila>();
        services.AddHostedService<WorkerDaFila>();

        // Os handoffs são a caixa de saída dos avisos à recepção; este worker envia os pendentes.
        services.AddOptions<AvisosDaRecepcaoOptions>()
            .Bind(configuration.GetSection(AvisosDaRecepcaoOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AvisosDaRecepcaoOptions>, AvisosDaRecepcaoOptionsValidator>();
        services.AddSingleton<ProcessadorDeAvisosDaRecepcao>();
        services.AddHostedService<WorkerDeAvisosDaRecepcao>();

        // Encerra conversas inativas e devolve ao agente as que passaram do tempo limite com a equipe.
        services.AddOptions<ConversasInativasOptions>()
            .Bind(configuration.GetSection(ConversasInativasOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ConversasInativasOptions>, ConversasInativasOptionsValidator>();
        services.AddSingleton<VerificadorDeConversasInativas>();
        services.AddHostedService<WorkerDeConversasInativas>();

        // Alertas ao operador: fila em memória, enviados pelo Telegram (ou só para o log, sem o bot configurado).
        services.AddOptions<AlertasOptions>()
            .Bind(configuration.GetSection(AlertasOptions.Secao))
            .Validate(
                o => string.IsNullOrWhiteSpace(o.TelegramTokenDoBot) == string.IsNullOrWhiteSpace(o.TelegramChatId),
                "Configure Alertas:TelegramTokenDoBot e Alertas:TelegramChatId juntos, ou nenhum dos dois.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AlertasOptions>, AlertasOptionsValidator>();
        services.AddSingleton<AlertasDoOperador>();
        services.AddSingleton<IAlertasDoOperador>(s => s.GetRequiredService<AlertasDoOperador>());
        services.AddHttpClient<CanalDeAlertasPeloTelegram>(client =>
            {
                client.BaseAddress = new Uri("https://api.telegram.org/");
                client.Timeout = TimeSpan.FromSeconds(15);
            })
            // Os logs de requisição gravariam a URL, que leva o token do bot.
            .RemoveAllLoggers();
        services.AddTransient<CanalDeAlertasNoLog>();
        services.AddTransient<ICanalDeAlertas>(s =>
            s.GetRequiredService<IOptions<AlertasOptions>>().Value.TelegramConfigurado
                ? s.GetRequiredService<CanalDeAlertasPeloTelegram>()
                : s.GetRequiredService<CanalDeAlertasNoLog>());
        services.AddSingleton<EnviadorDeAlertas>();
        services.AddHostedService(s => s.GetRequiredService<EnviadorDeAlertas>());
        services.AddSingleton<VerificadorDaOperacao>();
        services.AddHostedService<WorkerDaOperacao>();

        // LGPD: apaga os pacientes cujo prazo de retenção venceu.
        services.AddOptions<RetencaoOptions>()
            .Bind(configuration.GetSection(RetencaoOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RetencaoOptions>, RetencaoOptionsValidator>();
        services.AddSingleton<VerificadorDeRetencao>();
        services.AddHostedService<WorkerDeRetencao>();

        services.AddOptions<WhatsAppOptions>()
            .Bind(configuration.GetSection(WhatsAppOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<WhatsAppOptions>, WhatsAppOptionsValidator>();
        services.AddSingleton<AssinaturaWebhook>();
        services.AddScoped<ResolvedorDeClinica>();
        services.AddScoped<ReceptorDoWebhook>();

        AdicionarDataProtection(services, configuration);
        services.AddSingleton<ProtetorDeToken>();
        services.AddScoped<ICredenciaisWhatsApp, CredenciaisDaClinica>();

        // Sem retentativa automática aqui: repetir um POST poderia mandar a mesma mensagem duas vezes
        // ao paciente. Quem decide tentar de novo é o worker, com espera crescente.
        // O token não fica no HttpClient: cada envio usa o token da clínica dona do número.
        services.AddHttpClient<IWhatsAppGateway, WhatsAppCloudApiClient>(client =>
        {
            client.BaseAddress = new Uri(WhatsAppCloudApiClient.EnderecoBase);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        services.AddOptions<LlmOptions>()
            .Bind(configuration.GetSection(LlmOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<LlmOptions>, LlmOptionsValidator>();

        // O SDK da Anthropic controla timeout e novas tentativas (LlmOptions). O HttpClient não pode
        // cortar antes dele, por isso fica sem timeout próprio.
        services.AddHttpClient<ILlmClient, AnthropicLlmClient>(client => client.Timeout = Timeout.InfiniteTimeSpan);

        return services;
    }

    // As chaves que abrem os tokens das clínicas. Sem pasta configurada, o Data Protection usa a pasta
    // do usuário (bom para desenvolvimento). Em produção a pasta precisa sobreviver a novos deploys:
    // perder as chaves é perder os tokens, e cada clínica teria de cadastrar o seu de novo.
    private static void AdicionarDataProtection(IServiceCollection services, IConfiguration configuration)
    {
        var dataProtection = services.AddDataProtection().SetApplicationName("Atendente");

        var diretorio = configuration[ChaveDiretorioDasChaves];
        if (!string.IsNullOrWhiteSpace(diretorio))
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(diretorio));
        }
    }
}
