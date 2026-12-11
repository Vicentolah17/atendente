using Atendente.Domain.Acesso;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Application.Persistencia;

/// <summary>
/// Porta para o banco: os casos de uso consultam e gravam entidades sem conhecer o Postgres.
/// A implementação é o AppDbContext da Infrastructure.
/// </summary>
public interface IAppDbContext
{
    DbSet<Mensagem> Mensagens { get; }

    DbSet<Procedimento> Procedimentos { get; }

    DbSet<HorarioFuncionamento> HorariosFuncionamento { get; }

    DbSet<UsoMensal> UsosMensais { get; }

    DbSet<FechamentoMensal> FechamentosMensais { get; }

    DbSet<GastoDiario> GastosDiarios { get; }

    DbSet<Paciente> Pacientes { get; }

    DbSet<Conversa> Conversas { get; }

    /// <summary>As mudanças de estado das conversas. Normalmente lidas junto com a conversa; à parte, para apagar.</summary>
    DbSet<TransicaoConversa> TransicoesConversa { get; }

    DbSet<SolicitacaoAgendamento> SolicitacoesAgendamento { get; }

    DbSet<Handoff> Handoffs { get; }

    /// <summary>Usuários da API administrativa. Sem filtro de clínica: o login procura pelo e-mail.</summary>
    DbSet<Usuario> Usuarios { get; }

    /// <summary>A clínica do escopo, com os números de WhatsApp dela.</summary>
    /// <exception cref="Tenancy.TenantNaoDefinidoException">O escopo não tem clínica.</exception>
    Task<Clinica> CarregarClinicaAtualAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
