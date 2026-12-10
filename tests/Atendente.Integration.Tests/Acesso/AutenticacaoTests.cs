using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using Atendente.Application.Acesso;
using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Atendente.Integration.Tests.Acesso;

// O login e o token da API administrativa, por HTTP, com a Api inteira e o Postgres.
[Collection(ApiCollection.Nome)]
public class AutenticacaoTests(ApiComPostgresFactory postgres)
{
    private const string Senha = "senha-ficticia-de-teste";

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_SenhaCerta_DevolveTokenQueIdentificaOUsuario()
    {
        var admin = await CadastrarAdmin();
        using var client = postgres.CreateClient();

        var resposta = await client.PostAsJsonAsync("/auth/login", new { email = admin.Email, senha = Senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var login = await resposta.Content.ReadFromJsonAsync<RespostaDoLogin>(Cancelamento);
        Assert.False(string.IsNullOrWhiteSpace(login!.Token));
        Assert.InRange(login.ExpiraEm - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(61));

        var eu = await Eu(client, login.Token);
        Assert.Equal(admin.Id, eu.Id);
        Assert.Equal("Admin", eu.Papel);
        Assert.Null(eu.ClinicaId);
    }

    [Fact]
    public async Task Login_UsuarioDaClinica_TokenLevaAClinica()
    {
        var usuario = await CadastrarDaClinica(postgres.ClinicaId);
        using var client = postgres.CreateClient();

        var eu = await Eu(client, await Entrar(client, usuario.Email));

        Assert.Equal("Clinica", eu.Papel);
        Assert.Equal(postgres.ClinicaId, eu.ClinicaId);
    }

    [Fact]
    public async Task Login_EmailComMaiusculasEEspacos_Entra()
    {
        var admin = await CadastrarAdmin();
        using var client = postgres.CreateClient();

        var resposta = await client.PostAsJsonAsync("/auth/login", new { email = $"  {admin.Email.ToUpperInvariant()} ", senha = Senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    [Theory]
    [InlineData("senha-errada-de-teste")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Login_SenhaErradaOuVazia_Devolve401(string? senha)
    {
        var admin = await CadastrarAdmin();
        using var client = postgres.CreateClient();

        var resposta = await client.PostAsJsonAsync("/auth/login", new { email = admin.Email, senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Login_EmailSemConta_Devolve401IgualASenhaErrada()
    {
        using var client = postgres.CreateClient();

        var resposta = await client.PostAsJsonAsync("/auth/login", new { email = "ninguem@clinica.example", senha = Senha }, Cancelamento);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        Assert.Equal("E-mail ou senha inválidos.", (await resposta.Content.ReadFromJsonAsync<ProblemaDaApi>(Cancelamento))!.Title);
    }

    [Fact]
    public async Task Login_HashComParametrosAntigos_EntraETrocaOHash()
    {
        var antigo = new PasswordHasher<Usuario>(Options.Create(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV2,
        })).HashPassword(null!, Senha);
        var admin = await Cadastrar(Usuario.CriarAdmin(NovoEmail(), antigo, DateTimeOffset.UtcNow));
        using var client = postgres.CreateClient();

        await Entrar(client, admin.Email);

        await using var escopo = postgres.Services.CreateAsyncScope();
        var gravado = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Usuarios.AsNoTracking().SingleAsync(u => u.Id == admin.Id, Cancelamento);
        Assert.NotEqual(antigo, gravado.SenhaHash);
        Assert.Equal(ConferenciaDaSenha.Certa, escopo.ServiceProvider.GetRequiredService<IHashDeSenha>().Conferir(gravado.SenhaHash, Senha));
    }

    [Fact]
    public async Task Login_TentativasDemaisDoMesmoIp_Devolve429()
    {
        await using var api = postgres.WithWebHostBuilder(b => b.UseSetting("Autenticacao:TentativasDeLoginPorMinuto", "2"));
        using var client = api.CreateClient();
        var pedido = new { email = "ninguem@clinica.example", senha = Senha };

        await client.PostAsJsonAsync("/auth/login", pedido, Cancelamento);
        await client.PostAsJsonAsync("/auth/login", pedido, Cancelamento);
        var terceira = await client.PostAsJsonAsync("/auth/login", pedido, Cancelamento);

        Assert.Equal(HttpStatusCode.TooManyRequests, terceira.StatusCode);
    }

    [Fact]
    public async Task RotaProtegida_SemToken_Devolve401()
    {
        using var client = postgres.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/auth/eu", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/clinicas/{postgres.ClinicaId}", Cancelamento)).StatusCode);
    }

    [Theory]
    [InlineData("outra-chave-de-assinatura-ficticia-0000000001", "atendente-admin", 60)]
    [InlineData(ApiFactory.ChaveDeAssinatura, "outra-audiencia", 60)]
    [InlineData(ApiFactory.ChaveDeAssinatura, "atendente-admin", -10)]
    public async Task RotaProtegida_TokenComChaveAudienciaOuValidadeErrada_Devolve401(
        string chave, string audiencia, int minutosParaExpirar)
    {
        var admin = await CadastrarAdmin();
        var agora = DateTime.UtcNow;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "atendente",
            Audience = audiencia,
            Subject = new ClaimsIdentity([new Claim("sub", admin.Id.ToString()), new Claim("role", "Admin")]),
            IssuedAt = agora.AddMinutes(-70),
            NotBefore = agora.AddMinutes(-70),
            Expires = agora.AddMinutes(minutosParaExpirar),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(chave)), SecurityAlgorithms.HmacSha256),
        });
        using var client = postgres.CreateClient();

        var resposta = await Get(client, "/auth/eu", token);

        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    [Fact]
    public async Task Health_SemToken_ContinuaAberto()
    {
        using var client = postgres.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health", Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Clinica_Admin_VeQualquerClinica()
    {
        var outraClinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        var admin = await CadastrarAdmin();
        using var client = postgres.CreateClient();
        var token = await Entrar(client, admin.Email);

        var resposta = await Get(client, $"/clinicas/{outraClinicaId}", token);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var clinica = await resposta.Content.ReadFromJsonAsync<DadosDaClinica>(Cancelamento);
        Assert.Equal(outraClinicaId, clinica!.Id);
        Assert.Equal("Clínica Fictícia", clinica.Nome);
        Assert.Equal("Ativa", clinica.Status);
    }

    [Fact]
    public async Task Clinica_UsuarioDaClinica_VeSoAPropria()
    {
        var outraClinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        var usuario = await CadastrarDaClinica(postgres.ClinicaId);
        using var client = postgres.CreateClient();
        var token = await Entrar(client, usuario.Email);

        var propria = await Get(client, $"/clinicas/{postgres.ClinicaId}", token);
        var outra = await Get(client, $"/clinicas/{outraClinicaId}", token);

        Assert.Equal(HttpStatusCode.OK, propria.StatusCode);
        Assert.Equal(postgres.ClinicaId, (await propria.Content.ReadFromJsonAsync<DadosDaClinica>(Cancelamento))!.Id);
        Assert.Equal(HttpStatusCode.Forbidden, outra.StatusCode);
    }

    [Fact]
    public async Task Clinica_Inexistente_Devolve404()
    {
        var admin = await CadastrarAdmin();
        using var client = postgres.CreateClient();
        var token = await Entrar(client, admin.Email);

        var resposta = await Get(client, $"/clinicas/{Guid.CreateVersion7()}", token);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    private static string NovoEmail() => $"usuario-{Guid.NewGuid():N}@clinica.example";

    private Task<Usuario> CadastrarAdmin() => CadastrarComSenha(hash => Usuario.CriarAdmin(NovoEmail(), hash, DateTimeOffset.UtcNow));

    private Task<Usuario> CadastrarDaClinica(Guid clinicaId) =>
        CadastrarComSenha(hash => Usuario.CriarDaClinica(clinicaId, NovoEmail(), hash, DateTimeOffset.UtcNow));

    private async Task<Usuario> CadastrarComSenha(Func<string, Usuario> criar)
    {
        await using var escopo = postgres.Services.CreateAsyncScope();
        return await Cadastrar(criar(escopo.ServiceProvider.GetRequiredService<IHashDeSenha>().Gerar(Senha)));
    }

    private async Task<Usuario> Cadastrar(Usuario usuario)
    {
        await using var escopo = postgres.Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        contexto.Usuarios.Add(usuario);
        await contexto.SaveChangesAsync(Cancelamento);
        return usuario;
    }

    private static async Task<string> Entrar(HttpClient client, string email)
    {
        var resposta = await client.PostAsJsonAsync("/auth/login", new { email, senha = Senha }, Cancelamento);
        resposta.EnsureSuccessStatusCode();
        return (await resposta.Content.ReadFromJsonAsync<RespostaDoLogin>(Cancelamento))!.Token;
    }

    private static async Task<UsuarioAtual> Eu(HttpClient client, string token)
    {
        var resposta = await Get(client, "/auth/eu", token);
        resposta.EnsureSuccessStatusCode();
        return (await resposta.Content.ReadFromJsonAsync<UsuarioAtual>(Cancelamento))!;
    }

    private static Task<HttpResponseMessage> Get(HttpClient client, string url, string token)
    {
        var requisicao = new HttpRequestMessage(HttpMethod.Get, url);
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(requisicao, Cancelamento);
    }

    private sealed record RespostaDoLogin(string Token, DateTimeOffset ExpiraEm);

    private sealed record UsuarioAtual(Guid? Id, string? Papel, Guid? ClinicaId);

    private sealed record DadosDaClinica(Guid Id, string Nome, string Status);

    private sealed record ProblemaDaApi(string? Title);
}
