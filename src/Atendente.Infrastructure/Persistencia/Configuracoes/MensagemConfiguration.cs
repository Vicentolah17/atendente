using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class MensagemConfiguration : IEntityTypeConfiguration<Mensagem>
{
    public void Configure(EntityTypeBuilder<Mensagem> builder)
    {
        builder.ToTable("mensagens");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(m => m.ClinicaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Conversa>().WithMany().HasForeignKey(m => m.ConversaId).OnDelete(DeleteBehavior.Restrict);

        // O agente lê as últimas mensagens da conversa, da mais nova para a mais antiga.
        builder.HasIndex(m => new { m.ConversaId, m.CriadaEm });

        builder.Property(m => m.Direcao).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Tipo).HasMaxLength(Mensagem.TamanhoMaximoTipo);

        builder.Property(m => m.Wamid).HasMaxLength(MensagemEntrada.TamanhoMaximoWamid);

        // Cada webhook de status procura a mensagem pelo wamid.
        builder.HasIndex(m => m.Wamid).IsUnique();

        builder.Property(m => m.StatusEntrega).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.ErroEntrega).HasMaxLength(Mensagem.TamanhoMaximoErro);

        // Controle de concorrência pela coluna de sistema xmin do Postgres, que muda a cada UPDATE.
        // Se dois webhooks da mesma mensagem gravarem juntos, o segundo recebe um conflito e relê.
        builder.Property<uint>("Versao").IsRowVersion();
    }
}
