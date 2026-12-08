using Atendente.Application.Tenancy;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Integration.Tests.Tenancy;

/// <summary>
/// Entidade só de teste que pertence a uma clínica. As entidades reais passam a usar o
/// isolamento nos próximos passos; aqui ele é testado sozinho, com o mesmo filtro e interceptor.
/// </summary>
public sealed class AnotacaoDeTeste : IPertenceAClinica
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid ClinicaId { get; private set; }

    public string Texto { get; set; } = string.Empty;

    public static AnotacaoDeTeste Nova(string texto, Guid? clinicaId = null) =>
        new() { Texto = texto, ClinicaId = clinicaId ?? Guid.Empty };
}

/// <summary>
/// DbContext mínimo montado como o AppDbContext: mesmo filtro global e mesmo interceptor.
/// </summary>
public sealed class ContextoDeTesteDeIsolamento(DbContextOptions<ContextoDeTesteDeIsolamento> options, ITenantContext tenant)
    : DbContext(options), IContextoDeClinica
{
    public DbSet<AnotacaoDeTeste> Anotacoes => Set<AnotacaoDeTeste>();

    public ITenantContext Tenant => tenant;

    public Guid ClinicaIdAtual => tenant.ClinicaId;

    public static ContextoDeTesteDeIsolamento Criar(string connectionString, ITenantContext tenant) =>
        new(
            new DbContextOptionsBuilder<ContextoDeTesteDeIsolamento>()
                .UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(new IsolamentoPorClinicaInterceptor())
                .Options,
            tenant);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AnotacaoDeTeste>().ToTable("anotacoes_de_teste");
        modelBuilder.AplicarFiltroDeClinica(this);
    }
}
