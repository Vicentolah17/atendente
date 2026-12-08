using Atendente.Application.Persistencia;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.Persistencia;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<MensagemEntrada> MensagensEntrada => Set<MensagemEntrada>();

    public DbSet<Mensagem> Mensagens => Set<Mensagem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}
