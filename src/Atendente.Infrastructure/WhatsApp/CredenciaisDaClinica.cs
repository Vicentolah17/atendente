using Atendente.Application.WhatsApp;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace Atendente.Infrastructure.WhatsApp;

/// <summary>Número da clínica e o token, já descriptografado, para chamar a Cloud API.</summary>
public sealed record CredencialDeEnvio(string PhoneNumberId, string AccessToken);

public interface ICredenciaisWhatsApp
{
    /// <summary>Credencial do número que vai enviar, desde que ele seja da clínica atual.</summary>
    /// <exception cref="FalhaNoEnvioException">O número não existe ou é de outra clínica.</exception>
    Task<CredencialDeEnvio> ObterAsync(string phoneNumberId, CancellationToken cancellationToken);
}

/// <summary>
/// Busca o número no banco e descriptografa o token. Só entrega números da clínica do escopo:
/// a clínica A nunca envia mensagem usando o número (e o token) da clínica B.
/// </summary>
public sealed class CredenciaisDaClinica(AppDbContext contexto, ProtetorDeToken protetor) : ICredenciaisWhatsApp
{
    public async Task<CredencialDeEnvio> ObterAsync(string phoneNumberId, CancellationToken cancellationToken)
    {
        // numeros_whatsapp fica fora do filtro global, então a clínica é conferida aqui, explicitamente.
        var clinicaAtual = contexto.ClinicaIdAtual;

        var numero = await contexto.NumerosWhatsApp
            .AsNoTracking()
            .SingleOrDefaultAsync(n => n.PhoneNumberId == phoneNumberId && n.ClinicaId == clinicaAtual, cancellationToken)
            ?? throw new FalhaNoEnvioException($"O número {phoneNumberId} não está cadastrado para a clínica {clinicaAtual}.");

        return new CredencialDeEnvio(numero.PhoneNumberId, protetor.Revelar(numero.TokenCriptografado));
    }
}
