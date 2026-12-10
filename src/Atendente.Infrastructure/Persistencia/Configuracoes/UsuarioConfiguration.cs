using Atendente.Domain.Acesso;
using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class UsuarioConfiguration : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> builder)
    {
        // O banco garante o que o domínio garante: Admin sem clínica, usuário da clínica com clínica.
        builder.ToTable("usuarios", tabela => tabela.HasCheckConstraint(
            "ck_usuarios_papel_e_clinica",
            "(papel = 'Admin' AND clinica_id IS NULL) OR (papel = 'Clinica' AND clinica_id IS NOT NULL)"));

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.Email).HasMaxLength(Usuario.TamanhoMaximoEmail);
        builder.Property(u => u.SenhaHash).HasMaxLength(Usuario.TamanhoMaximoHash);
        builder.Property(u => u.Papel).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Clinica>().WithMany().HasForeignKey(u => u.ClinicaId).OnDelete(DeleteBehavior.Restrict);

        // O login procura pelo e-mail, que já chega normalizado: um e-mail, um usuário.
        builder.HasIndex(u => u.Email).IsUnique();
    }
}
