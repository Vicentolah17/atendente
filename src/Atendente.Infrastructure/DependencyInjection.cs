using System.Net.Http.Headers;
using Atendente.Application.Persistencia;
using Atendente.Application.WhatsApp;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Persistencia.Tenancy;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Infrastructure.WhatsApp.CloudApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Atendente.Infrastructure;

public static class DependencyInjection
{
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

        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<FilaOptions>()
            .Bind(configuration.GetSection(FilaOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<FilaOptions>, FilaOptionsValidator>();
        services.AddSingleton<ProcessadorDaFila>();
        services.AddHostedService<WorkerDaFila>();

        services.AddOptions<WhatsAppOptions>()
            .Bind(configuration.GetSection(WhatsAppOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<WhatsAppOptions>, WhatsAppOptionsValidator>();
        services.AddSingleton<AssinaturaWebhook>();

        // Sem retentativa automática aqui: repetir um POST poderia mandar a mesma mensagem duas vezes
        // ao paciente. Quem decide tentar de novo é o worker, com espera crescente.
        services.AddHttpClient<IWhatsAppGateway, WhatsAppCloudApiClient>((provider, client) =>
        {
            var whatsApp = provider.GetRequiredService<IOptions<WhatsAppOptions>>().Value;
            client.BaseAddress = new Uri(WhatsAppCloudApiClient.EnderecoBase);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", whatsApp.AccessToken);
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }
}
