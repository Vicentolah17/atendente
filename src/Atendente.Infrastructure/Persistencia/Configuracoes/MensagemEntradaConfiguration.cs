using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class MensagemEntradaConfiguration : IEntityTypeConfiguration<MensagemEntrada>
{
    public void Configure(EntityTypeBuilder<MensagemEntrada> builder)
    {
        builder.ToTable("mensagens_entrada");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(m => m.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(m => m.Wamid).HasMaxLength(MensagemEntrada.TamanhoMaximoWamid);

        // Idempotência: a Meta reenvia o webhook quando não recebe 200 a tempo,
        // e o banco recusa o mesmo wamid pela segunda vez.
        builder.HasIndex(m => m.Wamid).IsUnique();

        builder.Property(m => m.Remetente).HasMaxLength(MensagemEntrada.TamanhoMaximoRemetente);

        builder.Property(m => m.PayloadBruto).HasColumnType("jsonb");

        // Texto em vez de número: quem consulta o banco lê "Pendente", não 0.
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);

        builder.Property(m => m.UltimoErro).HasMaxLength(MensagemEntrada.TamanhoMaximoErro);

        // O worker procura mensagens pendentes, ou com reserva vencida, cuja hora de processar já chegou.
        builder.HasIndex(m => new { m.Status, m.ProximoProcessamentoEm });

        // Agrupamento: as outras mensagens do mesmo paciente na mesma clínica.
        builder.HasIndex(m => new { m.ClinicaId, m.Remetente, m.Status });
    }
}
