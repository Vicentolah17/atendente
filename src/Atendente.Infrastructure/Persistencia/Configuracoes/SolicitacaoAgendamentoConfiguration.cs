using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class SolicitacaoAgendamentoConfiguration : IEntityTypeConfiguration<SolicitacaoAgendamento>
{
    public void Configure(EntityTypeBuilder<SolicitacaoAgendamento> builder)
    {
        builder.ToTable("solicitacoes_agendamento");

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(s => s.ClinicaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Paciente>().WithMany().HasForeignKey(s => s.PacienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Conversa>().WithMany().HasForeignKey(s => s.ConversaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(s => s.Procedimento).HasMaxLength(SolicitacaoAgendamento.TamanhoMaximoProcedimento);
        builder.Property(s => s.Observacao).HasMaxLength(SolicitacaoAgendamento.TamanhoMaximoObservacao);
        builder.Property(s => s.Periodo).HasConversion<string>().HasMaxLength(10);
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);

        // A recepção confirma enquanto o agente pode estar mudando a preferência do mesmo pedido:
        // com a coluna xmin, quem gravar por último sobre um dado velho recebe conflito.
        builder.Property<uint>("Versao").IsRowVersion();

        // A recepção lista os pedidos da clínica por status, os mais antigos primeiro.
        builder.HasIndex(s => new { s.ClinicaId, s.Status, s.CriadaEm });

        // O agente procura os pedidos pendentes do paciente antes de registrar outro.
        builder.HasIndex(s => new { s.PacienteId, s.Status });
    }
}
