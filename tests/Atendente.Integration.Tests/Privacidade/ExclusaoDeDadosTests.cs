using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Application.Uso;
using Atendente.Domain.Uso;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Acesso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Atendente.Integration.Tests.Privacidade.DadosDePacienteDeTeste;

namespace Atendente.Integration.Tests.Privacidade;

// LGPD por HTTP: a clínica apaga os dados de um paciente a pedido dele, e o Admin ajusta o prazo de retenção.
[Collection(ApiCollection.Nome)]
public class ExclusaoDeDadosTests(ApiComPostgresFactory postgres)
{
    // Novembro de 2026 em Palmas: um mês já fechado quando os testes rodam.
    private static readonly DateTimeOffset EmNovembro = new(2026, 11, 10, 15, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Excluir_UsuarioDaClinica_ApagaTudoDoPacienteEMantemORestoDaClinica()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var paciente = await GravarAsync(postgres, clinicaId, EmNovembro);
        var outro = await GravarAsync(postgres, clinicaId, EmNovembro);
        await SomarUsoAsync(clinicaId);

        var resposta = await daClinica.DeleteAsync($"/clinicas/{clinicaId}/pacientes/{paciente.Id}", Cancelamento);

        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Equal(new Linhas(0, 0, 0, 0, 0, 0, 0, 1), await ContarAsync(postgres, clinicaId, paciente));
        Assert.Equal(new Linhas(1, 1, 2, 3, 1, 1, 2, 1), await ContarAsync(postgres, clinicaId, outro));
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes/{paciente.Id}", Cancelamento)).StatusCode);

        // O uso mensal não identifica ninguém: fica.
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var uso = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().UsosMensais.AsNoTracking().SingleAsync(Cancelamento);
        Assert.Equal(2, uso.Conversas);
    }

    [Fact]
    public async Task Excluir_MesJaTerminado_RelatorioDoMesNaoMuda()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var paciente = await GravarAsync(postgres, clinicaId, EmNovembro);
        var rota = $"/clinicas/{clinicaId}/relatorios-mensais/2026/11";
        var antes = await Ler(await daClinica.GetAsync(rota, Cancelamento));

        (await daClinica.DeleteAsync($"/clinicas/{clinicaId}/pacientes/{paciente.Id}", Cancelamento)).EnsureSuccessStatusCode();
        var depois = await Ler(await daClinica.GetAsync(rota, Cancelamento));

        Assert.Equal(JsonValueKind.Null, antes.GetProperty("fechadoEm").ValueKind);
        Assert.Equal(JsonValueKind.String, depois.GetProperty("fechadoEm").ValueKind);
        foreach (var grupo in new[] { "leads", "agendamentos", "handoffs", "tempoDeResposta" })
        {
            Assert.Equal(antes.GetProperty(grupo).GetRawText(), depois.GetProperty(grupo).GetRawText());
        }

        Assert.Equal(1, depois.GetProperty("leads").GetProperty("novos").GetInt32());
        Assert.Equal(1, depois.GetProperty("tempoDeResposta").GetProperty("respostas").GetInt32());
    }

    [Fact]
    public async Task Excluir_PacienteDeOutraClinica_Devolve404ENaoApagaNada()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var (outraClinicaId, _) = await ClinicaComUsuario();
        var daOutra = await GravarAsync(postgres, outraClinicaId, EmNovembro);

        var resposta = await daClinica.DeleteAsync($"/clinicas/{clinicaId}/pacientes/{daOutra.Id}", Cancelamento);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
        Assert.Equal(new Linhas(1, 1, 2, 3, 1, 1, 2, 1), await ContarAsync(postgres, outraClinicaId, daOutra));
        Assert.Equal(HttpStatusCode.Forbidden, (await daClinica.DeleteAsync($"/clinicas/{outraClinicaId}/pacientes/{daOutra.Id}", Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task DefinirRetencao_Admin_GuardaEMostraNaClinica()
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        Assert.Equal(12, (await Ler(await admin.GetAsync($"/clinicas/{clinicaId}", Cancelamento))).GetProperty("retencaoEmMeses").GetInt32());

        var resposta = await admin.PutAsJsonAsync($"/clinicas/{clinicaId}/retencao", new { meses = 24 }, Cancelamento);

        Assert.Equal(24, (await Ler(resposta)).GetProperty("retencaoEmMeses").GetInt32());
    }

    [Theory]
    [InlineData("""{"meses":0}""")]
    [InlineData("""{"meses":121}""")]
    [InlineData("""{}""")]
    public async Task DefinirRetencao_ForaDoLimite_Devolve400(string corpo)
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        var resposta = await admin.PutAsync(
            $"/clinicas/{clinicaId}/retencao", new StringContent(corpo, System.Text.Encoding.UTF8, "application/json"), Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task DefinirRetencao_UsuarioDaClinica_Devolve403()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();

        var resposta = await daClinica.PutAsJsonAsync($"/clinicas/{clinicaId}/retencao", new { meses = 1 }, Cancelamento);

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
    }

    private async Task<(Guid ClinicaId, HttpClient DaClinica)> ClinicaComUsuario()
    {
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        return (clinicaId, await ClientesAutenticados.DaClinicaAsync(postgres, clinicaId));
    }

    private async Task SomarUsoAsync(Guid clinicaId)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        await escopo.ServiceProvider.GetRequiredService<IRegistroDeUso>().SomarAsync(
            IncrementoDeUso.DeConversaIniciada() + IncrementoDeUso.DeConversaIniciada(), EmNovembro, Cancelamento);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta)
    {
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
    }
}
