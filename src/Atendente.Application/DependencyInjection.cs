using Atendente.Application.Acesso;
using Atendente.Application.Agenda;
using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Application.Conversas;
using Atendente.Application.Mensageria;
using Atendente.Application.Privacidade;
using Atendente.Application.Recepcao;
using Atendente.Application.Relatorios;
using Atendente.Application.Tenancy;
using Atendente.Application.Uso;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Atendente.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // O agente de IA atende cada grupo de mensagens; a mensagem fixa cobre a falha definitiva.
        services.AddScoped<IProcessarMensagemRecebida, AtenderPaciente>();
        services.AddScoped<IAvisarFalhaNoAtendimento, AvisarFalhaNoAtendimento>();
        services.AddScoped<IAtualizarStatusMensagem, AtualizarStatusMensagem>();

        // O aviso por template para a recepção, chamado pelo worker de avisos.
        services.AddScoped<IAvisarRecepcao, AvisarRecepcao>();

        // Os prazos da conversa (inatividade e tempo limite com a equipe), chamados pela rotina de conversas inativas.
        services.AddScoped<IAplicarPrazosDaConversa, AplicarPrazosDaConversa>();

        // O login da API administrativa.
        services.AddScoped<IEntrar, Entrar>();

        // O relatório do mês de uma clínica, pedido pela API administrativa.
        services.AddScoped<IGerarRelatorioMensal, GerarRelatorioMensal>();
        services.AddScoped<CalculadoraDoMes>();
        services.AddScoped<IFecharMeses, FecharMeses>();

        // LGPD: exclusão dos dados de um paciente, por pedido ou pela rotina de retenção.
        services.AddScoped<IExcluirDadosDoPaciente, ExcluirDadosDoPaciente>();

        // Os modelos de prompt são lidos uma vez; montar o prompt não guarda estado.
        services.AddSingleton<PromptBuilder>();

        // Ferramentas do agente: scoped, porque leem o banco no escopo da clínica atual.
        // TryAddEnumerable: chamar AddApplication de novo não registra a mesma ferramenta duas vezes.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, BuscarProcedimentos>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, ConsultarHorarios>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, ConsultarInformacoesClinica>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, AtualizarDadosPaciente>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, SolicitarAgendamento>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFerramentaDoAgente, TransferirParaHumano>());

        // Uma agenda por TipoAgenda; o seletor entrega a que a clínica escolheu.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgenda, SolicitacaoAgenda>());
        services.AddScoped<SeletorDeAgenda>();
        services.AddScoped<LoopDeFerramentas>();
        services.AddScoped<HistoricoDaConversa>();
        services.AddScoped<ContadorDeUso>();
        services.AddScoped<LimitesDeUso>();

        // Um por escopo: requisição ou mensagem do worker.
        services.AddScoped<ITenantContext, TenantContext>();

        return services;
    }
}
