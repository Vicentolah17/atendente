using Atendente.Application.Persistencia;
using Atendente.Application.Tenancy;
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

    public ITenantContext Tenant => tenant;

    public Guid ClinicaIdAtual => tenant.ClinicaId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Depois das configurações: o filtro vale para toda entidade que pertence a uma clínica.
        modelBuilder.AplicarFiltroDeClinica(this);
    }
}
