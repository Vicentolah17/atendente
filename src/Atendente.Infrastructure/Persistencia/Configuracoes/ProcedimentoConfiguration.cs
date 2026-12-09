using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class ProcedimentoConfiguration : IEntityTypeConfiguration<Procedimento>
{
    public void Configure(EntityTypeBuilder<Procedimento> builder)
    {
        builder.ToTable("procedimentos");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.HasOne<Clinica>().WithMany().HasForeignKey(p => p.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        builder.Property(p => p.Nome).HasMaxLength(Procedimento.TamanhoMaximoNome);
        builder.Property(p => p.Descricao).HasMaxLength(Procedimento.TamanhoMaximoDescricao);

        // O preço é um value object: vira duas colunas na própria tabela de procedimentos.
        builder.ComplexProperty(p => p.Preco, preco =>
        {
            preco.Property(x => x.Tipo).HasColumnName("preco_tipo").HasConversion<string>().HasMaxLength(20);
            preco.Property(x => x.Valor).HasColumnName("preco_valor").HasPrecision(10, 2);
        });
    }
}
