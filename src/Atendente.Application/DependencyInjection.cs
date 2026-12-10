using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Mensageria;
using Atendente.Application.Tenancy;
using Atendente.Application.Uso;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IProcessarMensagemRecebida, ProcessarMensagemRecebida>();
        services.AddScoped<IAtualizarStatusMensagem, AtualizarStatusMensagem>();

        // Os modelos de prompt são lidos uma vez; montar o prompt não guarda estado.
        services.AddSingleton<PromptBuilder>();

        // Ferramentas do agente: scoped, porque leem o banco no escopo da clínica atual.
        services.AddScoped<IFerramentaDoAgente, BuscarProcedimentos>();
        services.AddScoped<IFerramentaDoAgente, ConsultarHorarios>();
        services.AddScoped<IFerramentaDoAgente, ConsultarInformacoesClinica>();
        services.AddScoped<IFerramentaDoAgente, AtualizarDadosPaciente>();
        services.AddScoped<LoopDeFerramentas>();
        services.AddScoped<HistoricoDaConversa>();
        services.AddScoped<ContadorDeUso>();

        // Um por escopo: requisição ou mensagem do worker.
        services.AddScoped<ITenantContext, TenantContext>();

        return services;
    }
}
