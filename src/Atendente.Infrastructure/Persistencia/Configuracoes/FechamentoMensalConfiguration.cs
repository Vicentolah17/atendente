using Atendente.Domain.Clinicas;
using Atendente.Domain.Uso;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class FechamentoMensalConfiguration : IEntityTypeConfiguration<FechamentoMensal>
{
    public void Configure(EntityTypeBuilder<FechamentoMensal> builder)
    {
        builder.ToTable("fechamentos_mensais");

        builder.HasKey(f => f.Id);
        builder.Property(f => f.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(f => f.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        // Um fechamento por clínica e mês: o mês fechado não muda mais.
        builder.HasIndex(f => new { f.ClinicaId, f.Mes }).IsUnique();
    }
}
