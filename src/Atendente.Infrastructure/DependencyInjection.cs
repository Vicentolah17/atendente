using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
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
            .UseSnakeCaseNamingConvention());
        services.AddScoped<FilaDeEntrada>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddOptions<WhatsAppOptions>()
            .Bind(configuration.GetSection(WhatsAppOptions.Secao))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<WhatsAppOptions>, WhatsAppOptionsValidator>();
        services.AddSingleton<AssinaturaWebhook>();

        return services;
    }
}
