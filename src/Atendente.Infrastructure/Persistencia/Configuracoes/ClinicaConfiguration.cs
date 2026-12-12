using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class ClinicaConfiguration : IEntityTypeConfiguration<Clinica>
{
    public void Configure(EntityTypeBuilder<Clinica> builder)
    {
        builder.ToTable("clinicas", tabela => tabela.HasCheckConstraint(
            "ck_clinicas_retencao_em_meses",
            $"retencao_em_meses BETWEEN {Clinica.RetencaoMinimaEmMeses} AND {Clinica.RetencaoMaximaEmMeses}"));

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();

        builder.Property(c => c.Nome).HasMaxLength(Clinica.TamanhoMaximoNome);
        builder.Property(c => c.Nicho).HasMaxLength(Clinica.TamanhoMaximoNicho);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.FusoHorario).HasMaxLength(Clinica.TamanhoMaximoFusoHorario);
        builder.Property(c => c.Endereco).HasMaxLength(Clinica.TamanhoMaximoEndereco);
        builder.Property(c => c.Convenios).HasMaxLength(Clinica.TamanhoMaximoConvenios);
        builder.Property(c => c.FormasDePagamento).HasMaxLength(Clinica.TamanhoMaximoFormasDePagamento);
        builder.Property(c => c.TelefoneDaRecepcao).HasColumnName("telefone_recepcao").HasMaxLength(Clinica.TamanhoMaximoTelefone);
        builder.Property(c => c.TelefonePrincipal).HasColumnName("telefone_principal").HasMaxLength(Clinica.TamanhoMaximoTelefone);

        // A configuração do agente é um value object: vira colunas na própria tabela de clínicas.
        builder.ComplexProperty(c => c.Agente, agente =>
        {
            agente.Property(a => a.NomeDoAgente).HasColumnName("agente_nome").HasMaxLength(ConfiguracaoAgente.TamanhoMaximoNome);
            agente.Property(a => a.Tom).HasColumnName("agente_tom").HasMaxLength(ConfiguracaoAgente.TamanhoMaximoTom);
            agente.Property(a => a.RegrasExtras).HasColumnName("agente_regras_extras").HasMaxLength(ConfiguracaoAgente.TamanhoMaximoRegrasExtras);
            agente.Property(a => a.Modelo).HasColumnName("agente_modelo").HasMaxLength(ConfiguracaoAgente.TamanhoMaximoModelo);
            agente.Property(a => a.MaxTokens).HasColumnName("agente_max_tokens");
            agente.Property(a => a.LinkDoAvisoDePrivacidade).HasColumnName("agente_link_aviso_privacidade").HasMaxLength(ConfiguracaoAgente.TamanhoMaximoLink);
            agente.Property(a => a.Agenda).HasColumnName("agente_agenda").HasConversion<string>().HasMaxLength(30);
            agente.Property(a => a.MensagensPorPacientePorDia).HasColumnName("agente_mensagens_por_paciente_por_dia");
            agente.Property(a => a.GastoDiarioMaximoUsd).HasColumnName("agente_gasto_diario_maximo_usd").HasPrecision(10, 2);
        });

        builder.HasMany(c => c.NumerosWhatsApp)
            .WithOne()
            .HasForeignKey(n => n.ClinicaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(c => c.NumerosWhatsApp).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
