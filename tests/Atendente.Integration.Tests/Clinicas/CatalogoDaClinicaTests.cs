using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Atendente.Integration.Tests.Acesso;

namespace Atendente.Integration.Tests.Clinicas;

// Procedimentos e horários de uma clínica por HTTP: o Admin e a própria clínica cadastram.
[Collection(ApiCollection.Nome)]
public class CatalogoDaClinicaTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CriarProcedimento_UsuarioDaClinica_CriaEListaNaClinicaDele()
    {
        var (_, clinicaId, daClinica) = await ClinicaComUsuario();

        var resposta = await daClinica.PostAsJsonAsync($"/clinicas/{clinicaId}/procedimentos", new
        {
            nome = " Limpeza de pele ",
            descricao = "Sessão com extração.",
            preco = new { tipo = "Fixo", valor = 150.00m },
            duracaoEmMinutos = 60,
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var criado = await Ler(resposta);
        Assert.Equal("Limpeza de pele", criado.GetProperty("nome").GetString());
        Assert.Equal("Fixo", criado.GetProperty("preco").GetProperty("tipo").GetString());
        Assert.Equal(150.00m, criado.GetProperty("preco").GetProperty("valor").GetDecimal());
        Assert.True(criado.GetProperty("ativo").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await daClinica.GetAsync(resposta.Headers.Location, Cancelamento)).StatusCode);

        var lista = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/procedimentos", Cancelamento));
        Assert.Equal("Limpeza de pele", Assert.Single(lista.EnumerateArray()).GetProperty("nome").GetString());
    }

    [Theory]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"Fixo"}}""")]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"SobAvaliacao","valor":100}}""")]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"Fixo","valor":-1}}""")]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"Fixo","valor":10.555}}""")]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"Gratis"}}""")]
    [InlineData("""{"nome":"Peeling"}""")]
    [InlineData("""{"nome":"","preco":{"tipo":"SobAvaliacao"}}""")]
    [InlineData("""{"nome":"Peeling","preco":{"tipo":"SobAvaliacao"},"duracaoEmMinutos":0}""")]
    public async Task CriarProcedimento_DadoInvalido_Devolve400(string corpo)
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();

        var resposta = await admin.PostAsync($"/clinicas/{clinicaId}/procedimentos", Json(corpo), Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task CriarProcedimento_NomeJaUsadoNaClinica_Devolve409MasOutraClinicaPode()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        var (_, outraClinicaId, _) = await ClinicaComUsuario();
        await CriarProcedimento(admin, clinicaId, "Peeling");

        var repetido = await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/procedimentos", Peeling("PEELING"), Cancelamento);
        var naOutra = await admin.PostAsJsonAsync($"/clinicas/{outraClinicaId}/procedimentos", Peeling("Peeling"), Cancelamento);

        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        Assert.Equal(HttpStatusCode.Created, naOutra.StatusCode);
    }

    [Fact]
    public async Task EditarProcedimento_TrocaTudoEMantemONomeDele()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        var id = await CriarProcedimento(admin, clinicaId, "Peeling");

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/procedimentos/{id}", new
        {
            nome = "Peeling",
            preco = new { tipo = "APartirDe", valor = 250m },
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var editado = await Ler(resposta);
        Assert.Equal("APartirDe", editado.GetProperty("preco").GetProperty("tipo").GetString());
        Assert.Equal(JsonValueKind.Null, editado.GetProperty("duracaoEmMinutos").ValueKind);
    }

    [Fact]
    public async Task EditarProcedimento_NomeDeOutroDaClinica_Devolve409()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        await CriarProcedimento(admin, clinicaId, "Peeling");
        var id = await CriarProcedimento(admin, clinicaId, "Massagem");

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/procedimentos/{id}", Peeling("Peeling"), Cancelamento);

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
    }

    [Fact]
    public async Task DesativarEReativar_TrocaOAtivo()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        var id = await CriarProcedimento(admin, clinicaId, "Peeling");

        var desativado = await Ler(await admin.PostAsync($"/clinicas/{clinicaId}/procedimentos/{id}/desativar", null, Cancelamento));
        var reativado = await Ler(await admin.PostAsync($"/clinicas/{clinicaId}/procedimentos/{id}/reativar", null, Cancelamento));

        Assert.False(desativado.GetProperty("ativo").GetBoolean());
        Assert.True(reativado.GetProperty("ativo").GetBoolean());
    }

    [Fact]
    public async Task Procedimento_DeOutraClinica_NaoApareceNemMuda()
    {
        var (admin, clinicaId, daClinica) = await ClinicaComUsuario();
        var (_, outraClinicaId, _) = await ClinicaComUsuario();
        var daOutra = await CriarProcedimento(admin, outraClinicaId, "Peeling");

        // Pela rota da própria clínica, o procedimento da outra não existe.
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.GetAsync($"/clinicas/{clinicaId}/procedimentos/{daOutra}", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.PutAsJsonAsync($"/clinicas/{clinicaId}/procedimentos/{daOutra}", Peeling("Outro"), Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.PostAsync($"/clinicas/{clinicaId}/procedimentos/{daOutra}/desativar", null, Cancelamento)).StatusCode);
        Assert.Empty((await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/procedimentos", Cancelamento))).EnumerateArray());

        // Pela rota da outra clínica, o usuário nem entra.
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.GetAsync($"/clinicas/{outraClinicaId}/procedimentos", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.PutAsJsonAsync($"/clinicas/{outraClinicaId}/horarios", new { faixas = Array.Empty<object>() }, Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Catalogo_ClinicaInexistente_Devolve404()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var clinicaId = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/clinicas/{clinicaId}/procedimentos", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync($"/clinicas/{clinicaId}/procedimentos", Peeling("Peeling"), Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/clinicas/{clinicaId}/horarios", Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task SubstituirHorarios_TrocaASemanaInteiraEDevolveEmOrdem()
    {
        var (_, clinicaId, daClinica) = await ClinicaComUsuario();
        await daClinica.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new
        {
            faixas = new[] { new { diaDaSemana = "Saturday", abertura = "08:00:00", fechamento = "12:00:00" } },
        }, Cancelamento);

        var resposta = await daClinica.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new
        {
            faixas = new[]
            {
                new { diaDaSemana = "Sunday", abertura = "09:00:00", fechamento = "12:00:00" },
                new { diaDaSemana = "Monday", abertura = "14:00:00", fechamento = "18:00:00" },
                new { diaDaSemana = "Monday", abertura = "08:00:00", fechamento = "12:00:00" },
            },
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var semana = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/horarios", Cancelamento));
        Assert.Equal(
            ["Monday 08:00:00", "Monday 14:00:00", "Sunday 09:00:00"],
            semana.GetProperty("faixas").EnumerateArray().Select(f => $"{f.GetProperty("diaDaSemana").GetString()} {f.GetProperty("abertura").GetString()}"));
    }

    [Fact]
    public async Task SubstituirHorarios_ListaVazia_FicaSemHorarios()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new
        {
            faixas = new[] { new { diaDaSemana = "Monday", abertura = "08:00:00", fechamento = "12:00:00" } },
        }, Cancelamento);

        await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new { faixas = Array.Empty<object>() }, Cancelamento);

        Assert.Empty((await Ler(await admin.GetAsync($"/clinicas/{clinicaId}/horarios", Cancelamento))).GetProperty("faixas").EnumerateArray());
    }

    [Theory]
    [InlineData("""{"faixas":[{"diaDaSemana":"Monday","abertura":"12:00:00","fechamento":"08:00:00"}]}""")]
    [InlineData("""{"faixas":[{"diaDaSemana":"Monday","abertura":"08:00:00","fechamento":"12:00:00"},{"diaDaSemana":"Monday","abertura":"11:00:00","fechamento":"14:00:00"}]}""")]
    [InlineData("""{"faixas":[{"diaDaSemana":"Segunda","abertura":"08:00:00","fechamento":"12:00:00"}]}""")]
    [InlineData("""{"faixas":[{"diaDaSemana":"Monday","fechamento":"12:00:00"}]}""")]
    [InlineData("""{}""")]
    public async Task SubstituirHorarios_SemanaInvalida_Devolve400ENaoMexeNoQueTinha(string corpo)
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();
        await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new
        {
            faixas = new[] { new { diaDaSemana = "Monday", abertura = "08:00:00", fechamento = "12:00:00" } },
        }, Cancelamento);

        var resposta = await admin.PutAsync($"/clinicas/{clinicaId}/horarios", Json(corpo), Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        Assert.Single((await Ler(await admin.GetAsync($"/clinicas/{clinicaId}/horarios", Cancelamento))).GetProperty("faixas").EnumerateArray());
    }

    [Fact]
    public async Task SubstituirHorarios_FaixasQueSoEncostam_Aceita()
    {
        var (admin, clinicaId, _) = await ClinicaComUsuario();

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/horarios", new
        {
            faixas = new[]
            {
                new { diaDaSemana = "Monday", abertura = "08:00:00", fechamento = "12:00:00" },
                new { diaDaSemana = "Monday", abertura = "12:00:00", fechamento = "18:00:00" },
            },
        }, Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
    }

    /// <summary>Uma clínica nova, um Admin e um usuário dela, cada um já logado.</summary>
    private async Task<(HttpClient Admin, Guid ClinicaId, HttpClient DaClinica)> ClinicaComUsuario()
    {
        var admin = await ClientesAutenticados.AdminAsync(postgres);
        var resposta = await admin.PostAsJsonAsync("/clinicas", new { nome = $"Clínica Fictícia {Guid.NewGuid():N}", nicho = "Estética" }, Cancelamento);
        resposta.EnsureSuccessStatusCode();
        var clinicaId = (await Ler(resposta)).GetProperty("id").GetGuid();
        return (admin, clinicaId, await ClientesAutenticados.DaClinicaAsync(postgres, clinicaId));
    }

    private static async Task<Guid> CriarProcedimento(HttpClient client, Guid clinicaId, string nome)
    {
        var resposta = await client.PostAsJsonAsync($"/clinicas/{clinicaId}/procedimentos", Peeling(nome), Cancelamento);
        resposta.EnsureSuccessStatusCode();
        return (await Ler(resposta)).GetProperty("id").GetGuid();
    }

    private static object Peeling(string nome) => new { nome, preco = new { tipo = "SobAvaliacao" } };

    private static StringContent Json(string corpo) => new(corpo, Encoding.UTF8, "application/json");

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta) =>
        await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
}
