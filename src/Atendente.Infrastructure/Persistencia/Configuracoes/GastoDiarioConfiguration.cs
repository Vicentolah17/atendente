using Atendente.Domain.Clinicas;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class GastoDiarioConfiguration : IEntityTypeConfiguration<GastoDiario>
{
    public void Configure(EntityTypeBuilder<GastoDiario> builder)
    {
        builder.ToTable("gastos_diarios");

        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(g => g.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        // Uma linha por clínica e dia: é nela que o registro de uso soma (INSERT ... ON CONFLICT).
        builder.HasIndex(g => new { g.ClinicaId, g.Dia }).IsUnique();

        builder.Property(g => g.CustoEstimadoIaUsd).HasPrecision(14, 6);
    }
}
