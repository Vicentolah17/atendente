using Atendente.Domain.Clinicas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Atendente.Infrastructure.Persistencia.Configuracoes;

internal sealed class NumeroWhatsAppConfiguration : IEntityTypeConfiguration<NumeroWhatsApp>
{
    public void Configure(EntityTypeBuilder<NumeroWhatsApp> builder)
    {
        builder.ToTable("numeros_whatsapp");

        builder.HasKey(n => n.Id);
        builder.Property(n => n.Id).ValueGeneratedNever();

        builder.Property(n => n.PhoneNumberId).HasMaxLength(NumeroWhatsApp.TamanhoMaximoId);
        builder.Property(n => n.WabaId).HasMaxLength(NumeroWhatsApp.TamanhoMaximoId);
        builder.Property(n => n.TokenCriptografado).HasMaxLength(NumeroWhatsApp.TamanhoMaximoToken);

        // Um número da Meta atende uma clínica só: é assim que o webhook sabe de quem é a mensagem.
        builder.HasIndex(n => n.PhoneNumberId).IsUnique();
    }
}
