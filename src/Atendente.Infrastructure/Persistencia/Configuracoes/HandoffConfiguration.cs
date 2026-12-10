using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class HandoffConfiguration : IEntityTypeConfiguration<Handoff>
{
    public void Configure(EntityTypeBuilder<Handoff> builder)
    {
        builder.ToTable("handoffs");

        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(h => h.ClinicaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Paciente>().WithMany().HasForeignKey(h => h.PacienteId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(h => h.Origem).HasConversion<string>().HasMaxLength(30);
        builder.Property(h => h.Motivo).HasMaxLength(Handoff.TamanhoMaximoMotivo);
        builder.Property(h => h.Resumo).HasMaxLength(Handoff.TamanhoMaximoResumo);

        builder.Property(h => h.ResolvidoPor).HasConversion<string>().HasMaxLength(30);
        builder.Property(h => h.AvisoARecepcao).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.WamidDoAvisoARecepcao).HasMaxLength(200);
        builder.Property(h => h.UltimoErroDoAvisoARecepcao).HasMaxLength(Handoff.TamanhoMaximoErro);

        // O worker de avisos procura, em todas as clínicas, os avisos pendentes que já podem sair.
        builder.HasIndex(h => h.ProximoAvisoARecepcaoEm)
            .HasFilter("aviso_a_recepcao = 'Pendente'")
            .HasDatabaseName("ix_handoffs_aviso_a_recepcao_pendente");

        // No máximo um handoff aberto por conversa: dois workers transferindo juntos não abrem dois.
        builder.HasIndex(h => h.ConversaId)
            .IsUnique()
            .HasFilter("resolvido_em IS NULL")
            .HasDatabaseName("ix_handoffs_conversa_id_aberto");

        // A recepção lista os handoffs da clínica, os mais recentes primeiro.
        builder.HasIndex(h => new { h.ClinicaId, h.CriadoEm });
    }
}
