using Atendente.Domain.Clinicas;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class UsoMensalConfiguration : IEntityTypeConfiguration<UsoMensal>
{
    public void Configure(EntityTypeBuilder<UsoMensal> builder)
    {
        builder.ToTable("usos_mensais");

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(u => u.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        // Uma linha por clínica e mês: é nela que o registro de uso soma (INSERT ... ON CONFLICT).
        builder.HasIndex(u => new { u.ClinicaId, u.Mes }).IsUnique();

        builder.Property(u => u.CustoEstimadoIaUsd).HasPrecision(14, 6);
    }
}
