using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Integration.Tests.Acesso;

namespace Atendente.Integration.Tests.Clinicas;

// Cadastro e edição de clínicas por HTTP, com a Api inteira e o Postgres.
[Collection(ApiCollection.Nome)]
public class CadastroDeClinicasTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Criar_Admin_CriaAtivaComOFusoPadrao()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        var resposta = await admin.PostAsJsonAsync("/clinicas", new
        {
            nome = "  Clínica Nova Fictícia ",
            nicho = "Odontologia",
            endereco = "Quadra Fictícia, 100",
            convenios = "Só particular",
            telefoneDaRecepcao = "+5563900000077",
            formasDePagamento = "Pix e cartão",
            telefonePrincipal = "+5563900000078",
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var criada = await Ler(resposta);
        Assert.Equal($"/clinicas/{criada.GetProperty("id").GetGuid()}", resposta.Headers.Location?.AbsolutePath);
        Assert.Equal("Clínica Nova Fictícia", criada.GetProperty("nome").GetString());
        Assert.Equal("Ativa", criada.GetProperty("status").GetString());
        Assert.Equal("America/Araguaina", criada.GetProperty("fusoHorario").GetString());
        Assert.Equal("Só particular", criada.GetProperty("convenios").GetString());
        Assert.Equal("5563900000077", criada.GetProperty("telefoneDaRecepcao").GetString());
        Assert.Equal("Pix e cartão", criada.GetProperty("formasDePagamento").GetString());
        Assert.Equal("5563900000078", criada.GetProperty("telefonePrincipal").GetString());
        Assert.Empty(criada.GetProperty("numerosWhatsApp").EnumerateArray());

        var lida = await Ler(await admin.GetAsync(resposta.Headers.Location, Cancelamento));
        Assert.Equal("Quadra Fictícia, 100", lida.GetProperty("endereco").GetString());
    }

    [Theory]
    [InlineData("", "Estética", null, null, "nome")]
    [InlineData("Clínica Fictícia", "Estética", "Fuso/Inexistente", null, "fusoHorario")]
    [InlineData("Clínica Fictícia", "Estética", null, "(63) 9000-0000", "telefone")]
    public async Task Criar_DadoInvalido_Devolve400ComOCampo(string nome, string nicho, string? fuso, string? telefone, string campo)
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        var resposta = await admin.PostAsJsonAsync("/clinicas", new { nome, nicho, fusoHorario = fuso, telefoneDaRecepcao = telefone }, Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var erros = (await Ler(resposta)).GetProperty("errors");
        Assert.Contains(erros.EnumerateObject(), e => e.Name.Equals(campo, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RotasDoAdmin_UsuarioDaClinica_Devolve403()
    {
        using var daClinica = await ClientesAutenticados.DaClinicaAsync(postgres, postgres.ClinicaId);
        var cadastro = new { nome = "Clínica Fictícia", nicho = "Estética" };

        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.GetAsync("/clinicas", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PostAsJsonAsync("/clinicas", cadastro, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PutAsJsonAsync($"/clinicas/{postgres.ClinicaId}", cadastro, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PutAsJsonAsync($"/clinicas/{postgres.ClinicaId}/agente", new { }, Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PostAsync($"/clinicas/{postgres.ClinicaId}/suspender", null, Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Listar_Admin_TrazAsClinicasPorNome()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var id = await CriarClinica(admin);

        var lista = await Ler(await admin.GetAsync("/clinicas", Cancelamento));

        var nomes = lista.EnumerateArray().Select(c => c.GetProperty("nome").GetString()).ToList();
        Assert.Equal(nomes.Order(StringComparer.Ordinal), nomes);
        Assert.Contains(lista.EnumerateArray(), c => c.GetProperty("id").GetGuid() == id);
    }

    [Fact]
    public async Task Editar_Admin_TrocaOCadastroEApagaOQueVeioVazio()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var id = await CriarClinica(admin, endereco: "Quadra Fictícia, 100", telefone: "5563900000077");

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{id}", new
        {
            nome = "Nome Novo Fictício",
            nicho = "Fisioterapia",
            fusoHorario = "America/Sao_Paulo",
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var editada = await Ler(await admin.GetAsync($"/clinicas/{id}", Cancelamento));
        Assert.Equal("Nome Novo Fictício", editada.GetProperty("nome").GetString());
        Assert.Equal("Fisioterapia", editada.GetProperty("nicho").GetString());
        Assert.Equal("America/Sao_Paulo", editada.GetProperty("fusoHorario").GetString());
        Assert.Equal(JsonValueKind.Null, editada.GetProperty("endereco").ValueKind);
        Assert.Equal(JsonValueKind.Null, editada.GetProperty("telefoneDaRecepcao").ValueKind);
    }

    [Fact]
    public async Task Editar_ClinicaInexistente_Devolve404()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{Guid.CreateVersion7()}", new { nome = "Fictícia", nicho = "Estética" }, Cancelamento);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task ConfigurarAgente_Admin_GravaEOUsuarioDaClinicaVe()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var id = await CriarClinica(admin);

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{id}/agente", new
        {
            nomeDoAgente = "Lia",
            tom = "Acolhedor, sem gírias.",
            maxTokens = 800,
            linkDoAvisoDePrivacidade = "https://clinica-ficticia.example/privacidade",
            agenda = "Solicitacao",
            mensagensPorPacientePorDia = 30,
            gastoDiarioMaximoUsd = 4.5m,
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        using var daClinica = await ClientesAutenticados.DaClinicaAsync(postgres, id);
        var agente = (await Ler(await daClinica.GetAsync($"/clinicas/{id}", Cancelamento))).GetProperty("agente");
        Assert.Equal("Lia", agente.GetProperty("nomeDoAgente").GetString());
        Assert.Equal(800, agente.GetProperty("maxTokens").GetInt32());
        Assert.Equal("Solicitacao", agente.GetProperty("agenda").GetString());
        Assert.Equal(JsonValueKind.Null, agente.GetProperty("modelo").ValueKind);
        Assert.Equal(30, agente.GetProperty("mensagensPorPacientePorDia").GetInt32());
        Assert.Equal(4.5m, agente.GetProperty("gastoDiarioMaximoUsd").GetDecimal());
    }

    [Theory]
    [InlineData("""{"linkDoAvisoDePrivacidade":"http://clinica-ficticia.example/privacidade"}""")]
    [InlineData("""{"agenda":"Outra"}""")]
    [InlineData("""{"maxTokens":0}""")]
    [InlineData("""{"mensagensPorPacientePorDia":0}""")]
    [InlineData("""{"mensagensPorPacientePorDia":1001}""")]
    [InlineData("""{"gastoDiarioMaximoUsd":0}""")]
    [InlineData("""{"gastoDiarioMaximoUsd":10000.01}""")]
    [InlineData("""{"gastoDiarioMaximoUsd":1.005}""")]
    public async Task ConfigurarAgente_DadoInvalido_Devolve400(string corpo)
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var id = await CriarClinica(admin);

        var resposta = await admin.PutAsync($"/clinicas/{id}/agente", new StringContent(corpo, System.Text.Encoding.UTF8, "application/json"), Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task SuspenderEReativar_Admin_TrocaOStatus()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var id = await CriarClinica(admin);

        var suspensa = await Ler(await admin.PostAsync($"/clinicas/{id}/suspender", null, Cancelamento));
        var reativada = await Ler(await admin.PostAsync($"/clinicas/{id}/reativar", null, Cancelamento));

        Assert.Equal("Suspensa", suspensa.GetProperty("status").GetString());
        Assert.Equal("Ativa", reativada.GetProperty("status").GetString());
    }

    private static async Task<Guid> CriarClinica(HttpClient admin, string? endereco = null, string? telefone = null)
    {
        var resposta = await admin.PostAsJsonAsync("/clinicas", new
        {
            nome = $"Clínica Fictícia {Guid.NewGuid():N}",
            nicho = "Estética",
            endereco,
            telefoneDaRecepcao = telefone,
        }, Cancelamento);
        resposta.EnsureSuccessStatusCode();
        return (await Ler(resposta)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
}
