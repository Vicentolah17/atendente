using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class ClinicaConfiguration : IEntityTypeConfiguration<Clinica>
{
    public void Configure(EntityTypeBuilder<Clinica> builder)
    {
        builder.ToTable("clinicas");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.Nome).HasMaxLength(Clinica.TamanhoMaximoNome);
        builder.Property(c => c.Nicho).HasMaxLength(Clinica.TamanhoMaximoNicho);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.FusoHorario).HasMaxLength(Clinica.TamanhoMaximoFusoHorario);
        builder.Property(c => c.Endereco).HasMaxLength(Clinica.TamanhoMaximoEndereco);

        builder.HasMany(c => c.NumerosWhatsApp)
            .WithOne()
            .HasForeignKey(n => n.ClinicaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(c => c.NumerosWhatsApp).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
