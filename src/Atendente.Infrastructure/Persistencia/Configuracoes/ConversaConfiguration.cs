using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class ConversaConfiguration : IEntityTypeConfiguration<Conversa>
{
    public void Configure(EntityTypeBuilder<Conversa> builder)
    {
        builder.ToTable("conversas");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(c => c.ClinicaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Paciente>().WithMany().HasForeignKey(c => c.PacienteId).OnDelete(DeleteBehavior.Restrict);

        // Uma conversa por paciente: a encerrada reabre quando ele volta a escrever.
        // Se duas mensagens do mesmo paciente novo forem processadas juntas, o banco recusa a segunda conversa.
        builder.HasIndex(c => c.PacienteId).IsUnique();

        // A rotina de conversas inativas procura, em todas as clínicas, as abertas cuja janela fechou
        // e as que estão com a equipe há mais que o tempo limite.
        builder.HasIndex(c => c.JanelaAbertaAte)
            .HasFilter("estado <> 'Encerrada'")
            .HasDatabaseName("ix_conversas_janela_aberta_ate_abertas");
        builder.HasIndex(c => c.TransferidaParaHumanoEm)
            .HasFilter("estado = 'AguardandoHumano'")
            .HasDatabaseName("ix_conversas_transferida_para_humano_em_aguardando");

        builder.HasMany(c => c.Transicoes)
            .WithOne()
            .HasForeignKey(t => t.ConversaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(c => c.Transicoes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(c => c.Handoffs)
            .WithOne()
            .HasForeignKey(h => h.ConversaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(c => c.Handoffs).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property(c => c.Estado).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Resumo).HasMaxLength(Conversa.TamanhoMaximoResumo);
        builder.Property(c => c.PhoneNumberId).HasMaxLength(NumeroWhatsApp.TamanhoMaximoId);

        // A conversa vai mudar de estado por mais de um caminho (worker, recepção, rotina de inatividade).
        // Com a coluna xmin, quem gravar por último sobre um dado velho recebe conflito em vez de sobrescrever.
        builder.Property<uint>("Versao").IsRowVersion();
    }
}
