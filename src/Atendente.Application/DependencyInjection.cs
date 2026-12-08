using Atendente.Application.Mensageria;
using Atendente.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IProcessarMensagemRecebida, ProcessarMensagemRecebida>();
        services.AddScoped<IAtualizarStatusMensagem, AtualizarStatusMensagem>();

        // Um por escopo: requisição ou mensagem do worker.
        services.AddScoped<ITenantContext, TenantContext>();

        return services;
    }
}
