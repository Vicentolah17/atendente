using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class PacienteConfiguration : IEntityTypeConfiguration<Paciente>
{
    public void Configure(EntityTypeBuilder<Paciente> builder)
    {
        builder.ToTable("pacientes");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(p => p.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(p => p.Telefone).HasMaxLength(Paciente.TamanhoMaximoTelefone);
        builder.Property(p => p.Nome).HasMaxLength(Paciente.TamanhoMaximoNome);
        builder.Property(p => p.Origem).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.EtapaNoFunil).HasConversion<string>().HasMaxLength(30);
        builder.Property(p => p.Interesse).HasMaxLength(Paciente.TamanhoMaximoInteresse);
        builder.Property(p => p.Urgencia).HasConversion<string>().HasMaxLength(10);

        // Cada mensagem recebida procura o paciente pelo telefone. O mesmo telefone pode ser
        // paciente de outra clínica, mas nunca aparece duas vezes na mesma.
        builder.HasIndex(p => new { p.ClinicaId, p.Telefone }).IsUnique();
    }
}
