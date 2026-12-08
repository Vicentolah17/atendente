using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.WhatsApp.Webhook;

/// <summary>A clínica dona de um número do WhatsApp e se ela está atendendo.</summary>
public sealed record ClinicaDoNumero(Guid ClinicaId, bool Ativa);

/// <summary>
/// Descobre de qual clínica é o phone_number_id que veio no webhook. É a porta de entrada do
/// multi-tenant: antes daqui não existe clínica definida, depois daqui tudo carrega a ClinicaId.
/// </summary>
public sealed class ResolvedorDeClinica(AppDbContext contexto)
{
    /// <summary>Devolve null quando o número não está cadastrado para nenhuma clínica.</summary>
    public Task<ClinicaDoNumero?> ResolverAsync(string phoneNumberId, CancellationToken cancellationToken) =>
        // clinicas e numeros_whatsapp ficam fora do filtro de clínica: a consulta funciona sem tenant.
        (from numero in contexto.NumerosWhatsApp
         join clinica in contexto.Clinicas on numero.ClinicaId equals clinica.Id
         where numero.PhoneNumberId == phoneNumberId
         select new ClinicaDoNumero(clinica.Id, clinica.Status == StatusClinica.Ativa))
        .SingleOrDefaultAsync(cancellationToken);
}
