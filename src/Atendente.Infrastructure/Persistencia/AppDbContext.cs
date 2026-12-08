using Atendente.Application.Persistencia;
using Atendente.Application.Tenancy;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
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

    public ITenantContext Tenant => tenant;

    public Guid ClinicaIdAtual => tenant.ClinicaId;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Depois das configurações: o filtro vale para toda entidade que pertence a uma clínica.
        modelBuilder.AplicarFiltroDeClinica(this);
    }
}
