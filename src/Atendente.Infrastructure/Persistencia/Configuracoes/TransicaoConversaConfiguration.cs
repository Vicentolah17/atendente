using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class TransicaoConversaConfiguration : IEntityTypeConfiguration<TransicaoConversa>
{
    public void Configure(EntityTypeBuilder<TransicaoConversa> builder)
    {
        builder.ToTable("transicoes_conversa");

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(t => t.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(t => t.De).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.Para).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.Motivo).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.Detalhe).HasMaxLength(TransicaoConversa.TamanhoMaximoDetalhe);

        // O histórico de uma conversa é lido em ordem cronológica.
        builder.HasIndex(t => new { t.ConversaId, t.OcorreuEm });
    }
}
