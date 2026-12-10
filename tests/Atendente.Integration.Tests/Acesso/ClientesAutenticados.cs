using System.Net.Http.Headers;
using System.Net.Http.Json;
using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Acesso;

/// <summary>Cria um usuário novo, entra pela própria Api e devolve um HttpClient já com o token.</summary>
internal static class ClientesAutenticados
{
    public const string Senha = "senha-ficticia-de-teste";

    public static Task<HttpClient> AdminAsync(ApiComPostgresFactory api) =>
        CriarAsync(api, hash => Usuario.CriarAdmin(NovoEmail(), hash, DateTimeOffset.UtcNow));

    public static Task<HttpClient> DaClinicaAsync(ApiComPostgresFactory api, Guid clinicaId) =>
        CriarAsync(api, hash => Usuario.CriarDaClinica(clinicaId, NovoEmail(), hash, DateTimeOffset.UtcNow));

    /// <summary>Entra com um usuário que já existe.</summary>
    public static async Task<HttpClient> EntrarAsync(ApiComPostgresFactory api, string email, string senha = Senha)
    {
        var client = api.CreateClient();
        var resposta = await client.PostAsJsonAsync("/auth/login", new { email, senha }, TestContext.Current.CancellationToken);
        resposta.EnsureSuccessStatusCode();
        var login = await resposta.Content.ReadFromJsonAsync<Login>(TestContext.Current.CancellationToken);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return client;
    }

    public static string NovoEmail() => $"usuario-{Guid.NewGuid():N}@clinica.example";

    private static async Task<HttpClient> CriarAsync(ApiComPostgresFactory api, Func<string, Usuario> criar)
    {
        Usuario usuario;
        await using (var escopo = api.Services.CreateAsyncScope())
        {
            usuario = criar(escopo.ServiceProvider.GetRequiredService<IHashDeSenha>().Gerar(Senha));
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            contexto.Usuarios.Add(usuario);
            await contexto.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return await EntrarAsync(api, usuario.Email);
    }

    private sealed record Login(string Token);
}
