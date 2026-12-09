using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class HorarioFuncionamentoConfiguration : IEntityTypeConfiguration<HorarioFuncionamento>
{
    public void Configure(EntityTypeBuilder<HorarioFuncionamento> builder)
    {
        builder.ToTable("horarios_funcionamento");

        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(h => h.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(h => h.DiaDaSemana).HasConversion<string>().HasMaxLength(20);

        // TimeOnly vira "time" no Postgres: hora do dia, sem data nem fuso (o fuso é o da clínica).
        builder.Property(h => h.Abertura).HasColumnType("time");
        builder.Property(h => h.Fechamento).HasColumnType("time");
    }
}
