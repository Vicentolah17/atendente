using Atendente.Application.Persistencia;
using Atendente.Application.Tenancy;
using Atendente.Domain.Acesso;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Atendente.Infrastructure.Persistencia.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
    : DbContext(options), IAppDbContext, IContextoDeClinica
{
    public DbSet<MensagemEntrada> MensagensEntrada => Set<MensagemEntrada>();

    public DbSet<Mensagem> Mensagens => Set<Mensagem>();

    public DbSet<Clinica> Clinicas => Set<Clinica>();

    /// <summary>Fora do filtro de clínica: é aqui que o phone_number_id do webhook vira uma ClinicaId.</summary>
    public DbSet<NumeroWhatsApp> NumerosWhatsApp => Set<NumeroWhatsApp>();

    public DbSet<Procedimento> Procedimentos => Set<Procedimento>();

    public DbSet<HorarioFuncionamento> HorariosFuncionamento => Set<HorarioFuncionamento>();

    public DbSet<Paciente> Pacientes => Set<Paciente>();

    public DbSet<Conversa> Conversas => Set<Conversa>();

    public DbSet<TransicaoConversa> TransicoesConversa => Set<TransicaoConversa>();

    public DbSet<UsoMensal> UsosMensais => Set<UsoMensal>();

    public DbSet<FechamentoMensal> FechamentosMensais => Set<FechamentoMensal>();

    public DbSet<GastoDiario> GastosDiarios => Set<GastoDiario>();

    public DbSet<SolicitacaoAgendamento> SolicitacoesAgendamento => Set<SolicitacaoAgendamento>();

    public DbSet<Handoff> Handoffs => Set<Handoff>();

    public DbSet<Usuario> Usuarios => Set<Usuario>();

    public ITenantContext Tenant => tenant;

    public Task<Clinica> CarregarClinicaAtualAsync(CancellationToken cancellationToken)
    {
        // A tabela de clínicas não tem filtro: a clínica atual é a do escopo, e sem ela não há o que carregar.
        if (!tenant.EstaDefinido)
        {
            throw new TenantNaoDefinidoException();
        }

        var clinicaId = tenant.ClinicaId;
        return Clinicas.Include(c => c.NumerosWhatsApp).SingleAsync(c => c.Id == clinicaId, cancellationToken);
    }

    public Guid ClinicaIdAtual => tenant.ClinicaId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Depois das configurações: o filtro vale para toda entidade que pertence a uma clínica.
        modelBuilder.AplicarFiltroDeClinica(this);
    }
}
