using System.Globalization;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests;

/// <summary>
/// Cadastra clínicas fictícias, com número do WhatsApp e token criptografado, como a Api faria.
/// </summary>
internal static class ClinicasDeTeste
{
    public const string Token = "access-token-ficticio";

    private const string WabaId = "100000000000001";

    /// <summary>Um phone_number_id que nenhum outro teste usa: só dígitos, como os da Meta.</summary>
    public static string NovoPhoneNumberId() =>
        Random.Shared.NextInt64(100_000_000_000_000, 999_999_999_999_999).ToString(CultureInfo.InvariantCulture);

    public static async Task<Guid> CadastrarAsync(
        IServiceProvider servicos,
        string phoneNumberId,
        string token = Token,
        bool suspensa = false)
    {
        await using var escopo = servicos.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var protetor = escopo.ServiceProvider.GetRequiredService<ProtetorDeToken>();

        var clinica = Clinica.Criar("Clínica Fictícia", "Estética", DateTimeOffset.UtcNow);
        clinica.AdicionarNumeroWhatsApp(phoneNumberId, WabaId, protetor.Proteger(token));
        if (suspensa)
        {
            clinica.Suspender();
        }

        contexto.Clinicas.Add(clinica);
        await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);

        return clinica.Id;
    }
}
