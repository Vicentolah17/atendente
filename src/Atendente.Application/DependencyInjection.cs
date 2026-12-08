using Atendente.Application.Mensageria;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IProcessarMensagemRecebida, ProcessarMensagemRecebida>();
        services.AddScoped<IAtualizarStatusMensagem, AtualizarStatusMensagem>();

        return services;
    }
}
