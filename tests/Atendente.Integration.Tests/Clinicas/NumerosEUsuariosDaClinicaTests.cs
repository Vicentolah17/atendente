using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
using Atendente.Integration.Tests.Acesso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Clinicas;

// Os números do WhatsApp e os usuários de uma clínica, cadastrados pelo Admin por HTTP.
[Collection(ApiCollection.Nome)]
public class NumerosEUsuariosDaClinicaTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AdicionarNumero_Admin_LigaOnumeroEGuardaOTokenCriptografado()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);
        var phoneNumberId = ClinicasDeTeste.NovoPhoneNumberId();

        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/numeros-whatsapp", new
        {
            phoneNumberId,
            wabaId = "100000000000009",
            accessToken = "token-da-meta-ficticio",
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var corpo = await resposta.Content.ReadAsStringAsync(Cancelamento);
        Assert.DoesNotContain("token-da-meta-ficticio", corpo, StringComparison.Ordinal);

        var clinica = await Ler(await admin.GetAsync($"/clinicas/{clinicaId}", Cancelamento));
        var numero = Assert.Single(clinica.GetProperty("numerosWhatsApp").EnumerateArray());
        Assert.Equal(phoneNumberId, numero.GetProperty("phoneNumberId").GetString());
        Assert.False(numero.TryGetProperty("accessToken", out _));

        Assert.Equal("token-da-meta-ficticio", await TokenGravado(phoneNumberId));
    }

    [Fact]
    public async Task AdicionarNumero_JaLigadoAOutraClinica_Devolve409()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);

        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/numeros-whatsapp", new
        {
            phoneNumberId = WhatsApp.WebhookDeTeste.PhoneNumberId,
            wabaId = "100000000000009",
            accessToken = "token-da-meta-ficticio",
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
    }

    [Fact]
    public async Task AdicionarNumero_IdComLetras_Devolve400()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);

        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/numeros-whatsapp", new
        {
            phoneNumberId = "numero-errado",
            wabaId = "100000000000009",
            accessToken = "token-da-meta-ficticio",
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task TrocarToken_NumeroDaClinica_GuardaONovo()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);
        var phoneNumberId = await AdicionarNumero(admin, clinicaId);

        var resposta = await admin.PutAsJsonAsync(
            $"/clinicas/{clinicaId}/numeros-whatsapp/{phoneNumberId}/token", new { accessToken = "token-novo-ficticio" }, Cancelamento);

        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Equal("token-novo-ficticio", await TokenGravado(phoneNumberId));
    }

    [Fact]
    public async Task TrocarToken_NumeroDeOutraClinica_Devolve404SemTrocar()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);
        var outraClinicaId = await CriarClinica(admin);
        var phoneNumberId = await AdicionarNumero(admin, outraClinicaId);

        var resposta = await admin.PutAsJsonAsync(
            $"/clinicas/{clinicaId}/numeros-whatsapp/{phoneNumberId}/token", new { accessToken = "token-novo-ficticio" }, Cancelamento);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
        Assert.Equal("token-da-meta-ficticio", await TokenGravado(phoneNumberId));
    }

    [Fact]
    public async Task CriarUsuario_Admin_UsuarioEntraEVeSoASuaClinica()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);
        var email = ClientesAutenticados.NovoEmail();

        var resposta = await admin.PostAsJsonAsync(
            $"/clinicas/{clinicaId}/usuarios", new { email = email.ToUpperInvariant(), senha = ClientesAutenticados.Senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var criado = await Ler(resposta);
        Assert.Equal(email, criado.GetProperty("email").GetString());
        Assert.False(criado.TryGetProperty("senha", out _));

        using var usuario = await ClientesAutenticados.EntrarAsync(postgres, email);
        Assert.Equal(HttpStatusCode.OK, (await usuario.GetAsync($"/clinicas/{clinicaId}", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await usuario.GetAsync($"/clinicas/{postgres.ClinicaId}", Cancelamento)).StatusCode);

        var lista = await Ler(await admin.GetAsync($"/clinicas/{clinicaId}/usuarios", Cancelamento));
        Assert.Equal(email, Assert.Single(lista.EnumerateArray()).GetProperty("email").GetString());
    }

    [Fact]
    public async Task CriarUsuario_EmailJaUsado_Devolve409()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);
        var pedido = new { email = ClientesAutenticados.NovoEmail(), senha = ClientesAutenticados.Senha };
        (await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/usuarios", pedido, Cancelamento)).EnsureSuccessStatusCode();

        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/usuarios", pedido, Cancelamento);

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
    }

    [Theory]
    [InlineData("sem-arroba.example", "senha-ficticia-de-teste")]
    [InlineData("equipe@clinica.example", "curta")]
    public async Task CriarUsuario_EmailOuSenhaInvalidos_Devolve400(string email, string senha)
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = await CriarClinica(admin);

        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/usuarios", new { email, senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task RotasDeNumerosEUsuarios_UsuarioDaClinica_Devolve403()
    {
        using var daClinica = await ClientesAutenticados.DaClinicaAsync(postgres, postgres.ClinicaId);

        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.GetAsync($"/clinicas/{postgres.ClinicaId}/usuarios", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PostAsJsonAsync(
            $"/clinicas/{postgres.ClinicaId}/usuarios", new { email = ClientesAutenticados.NovoEmail(), senha = ClientesAutenticados.Senha }, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PostAsJsonAsync(
            $"/clinicas/{postgres.ClinicaId}/numeros-whatsapp", new { phoneNumberId = "1", wabaId = "1", accessToken = "x" }, Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Usuarios_ClinicaInexistente_Devolve404()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/clinicas/{Guid.CreateVersion7()}/usuarios", Cancelamento)).StatusCode);
    }

    private static async Task<Guid> CriarClinica(HttpClient admin)
    {
        var resposta = await admin.PostAsJsonAsync("/clinicas", new { nome = $"Clínica Fictícia {Guid.NewGuid():N}", nicho = "Estética" }, Cancelamento);
        resposta.EnsureSuccessStatusCode();
        return (await Ler(resposta)).GetProperty("id").GetGuid();
    }

    private static async Task<string> AdicionarNumero(HttpClient admin, Guid clinicaId)
    {
        var phoneNumberId = ClinicasDeTeste.NovoPhoneNumberId();
        var resposta = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/numeros-whatsapp", new
        {
            phoneNumberId,
            wabaId = "100000000000009",
            accessToken = "token-da-meta-ficticio",
        }, Cancelamento);
        resposta.EnsureSuccessStatusCode();
        return phoneNumberId;
    }

    private async Task<string> TokenGravado(string phoneNumberId)
    {
        await using var escopo = postgres.Services.CreateAsyncScope();
        var numero = await escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .NumerosWhatsApp.AsNoTracking().SingleAsync(n => n.PhoneNumberId == phoneNumberId, Cancelamento);
        Assert.NotEqual("token-da-meta-ficticio", numero.TokenCriptografado);
        return escopo.ServiceProvider.GetRequiredService<ProtetorDeToken>().Revelar(numero.TokenCriptografado);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
}
