using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Acesso;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Consultas;

// Leitura de pacientes, conversas, solicitações e handoffs por HTTP, com paginação.
// Cada teste usa uma clínica nova, para os totais não dependerem dos outros testes.
[Collection(ApiCollection.Nome)]
public class ConsultasDaClinicaTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 2, 13, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pacientes_PaginaDe2_TrazOsMaisRecentesEOTotal()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        for (var i = 0; i < 5; i++)
        {
            await GravarConversa(clinicaId, Inicio.AddHours(i));
        }

        var primeira = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes?pagina=1&tamanho=2", Cancelamento));
        var ultima = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes?pagina=3&tamanho=2", Cancelamento));

        Assert.Equal(5, primeira.GetProperty("total").GetInt32());
        Assert.Equal(3, primeira.GetProperty("totalDePaginas").GetInt32());
        Assert.Equal(
            [Inicio.AddHours(4), Inicio.AddHours(3)],
            primeira.GetProperty("itens").EnumerateArray().Select(p => p.GetProperty("primeiroContatoEm").GetDateTimeOffset()));
        Assert.Equal(Inicio, Assert.Single(ultima.GetProperty("itens").EnumerateArray()).GetProperty("primeiroContatoEm").GetDateTimeOffset());
    }

    [Fact]
    public async Task Pacientes_SemPagina_UsaOPadraoDe20()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        await GravarConversa(clinicaId, Inicio);

        var pagina = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes", Cancelamento));

        Assert.Equal(1, pagina.GetProperty("numeroDaPagina").GetInt32());
        Assert.Equal(20, pagina.GetProperty("tamanho").GetInt32());
        Assert.Equal(1, pagina.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Pacientes_FiltroPelaEtapa_TrazSoOsQualificados()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        await GravarConversa(clinicaId, Inicio);
        var qualificado = await GravarConversa(clinicaId, Inicio.AddHours(1), nome: "Paciente Fictícia", interesse: "Limpeza de pele");

        var pagina = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes?etapa=Qualificado", Cancelamento));

        var paciente = Assert.Single(pagina.GetProperty("itens").EnumerateArray());
        Assert.Equal(qualificado.PacienteId, paciente.GetProperty("id").GetGuid());
        Assert.Equal("Paciente Fictícia", paciente.GetProperty("nome").GetString());
        Assert.Equal("Qualificado", paciente.GetProperty("etapaNoFunil").GetString());
    }

    [Theory]
    [InlineData("pacientes?pagina=0")]
    [InlineData("pacientes?tamanho=101")]
    [InlineData("pacientes?tamanho=0")]
    [InlineData("pacientes?etapa=Inexistente")]
    [InlineData("conversas?estado=Inexistente")]
    [InlineData("solicitacoes?status=Inexistente")]
    [InlineData("handoffs?abertos=talvez")]
    public async Task Listar_ParametroInvalido_Devolve400(string rota)
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();

        var resposta = await daClinica.GetAsync($"/clinicas/{clinicaId}/{rota}", Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
    }

    [Fact]
    public async Task Paciente_PorId_TrazODaClinicaE404ParaODeOutra()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var (outraClinicaId, _) = await ClinicaComUsuario();
        var daMinha = await GravarConversa(clinicaId, Inicio);
        var daOutra = await GravarConversa(outraClinicaId, Inicio);

        var resposta = await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes/{daMinha.PacienteId}", Cancelamento);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(daMinha.Telefone, (await Ler(resposta)).GetProperty("telefone").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.GetAsync($"/clinicas/{clinicaId}/pacientes/{daOutra.PacienteId}", Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Conversas_FiltroPeloEstado_TrazAsComAEquipeComOPaciente()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        await GravarConversa(clinicaId, Inicio);
        var transferida = await GravarConversa(clinicaId, Inicio.AddHours(1), transferir: true);

        var pagina = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/conversas?estado=AguardandoHumano", Cancelamento));

        var conversa = Assert.Single(pagina.GetProperty("itens").EnumerateArray());
        Assert.Equal(transferida.ConversaId, conversa.GetProperty("id").GetGuid());
        Assert.Equal(transferida.Telefone, conversa.GetProperty("paciente").GetProperty("telefone").GetString());
        Assert.Equal("AguardandoHumano", conversa.GetProperty("estado").GetString());
        Assert.Equal(2, (await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/conversas", Cancelamento))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Conversa_PorId_TrazOResumoEAsTransicoesEmOrdem()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var gravada = await GravarConversa(clinicaId, Inicio, transferir: true, resumo: "Perguntou o preço da limpeza de pele.");

        var conversa = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/conversas/{gravada.ConversaId}", Cancelamento));

        Assert.Equal("Perguntou o preço da limpeza de pele.", conversa.GetProperty("resumo").GetString());
        var ultima = conversa.GetProperty("transicoes").EnumerateArray().Last();
        Assert.Equal("AguardandoHumano", ultima.GetProperty("para").GetString());
        Assert.Equal("TransferenciaParaHumano", ultima.GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task Mensagens_PaginaDe2_VemDaPrimeiraParaAUltima()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var gravada = await GravarConversa(clinicaId, Inicio, mensagens: 3);
        var rota = $"/clinicas/{clinicaId}/conversas/{gravada.ConversaId}/mensagens";

        var primeira = await Ler(await daClinica.GetAsync($"{rota}?tamanho=2", Cancelamento));
        var segunda = await Ler(await daClinica.GetAsync($"{rota}?tamanho=2&pagina=2", Cancelamento));

        Assert.Equal(3, primeira.GetProperty("total").GetInt32());
        Assert.Equal(["Mensagem 1", "Mensagem 2"], primeira.GetProperty("itens").EnumerateArray().Select(m => m.GetProperty("conteudo").GetString()));
        var ultima = Assert.Single(segunda.GetProperty("itens").EnumerateArray());
        Assert.Equal("Mensagem 3", ultima.GetProperty("conteudo").GetString());
        Assert.Equal("Entrada", ultima.GetProperty("direcao").GetString());
    }

    [Fact]
    public async Task Conversa_DeOutraClinica_Devolve404()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var (outraClinicaId, _) = await ClinicaComUsuario();
        var daOutra = await GravarConversa(outraClinicaId, Inicio, mensagens: 1);

        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.GetAsync($"/clinicas/{clinicaId}/conversas/{daOutra.ConversaId}", Cancelamento)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await daClinica.GetAsync($"/clinicas/{clinicaId}/conversas/{daOutra.ConversaId}/mensagens", Cancelamento)).StatusCode);
    }

    [Fact]
    public async Task Solicitacoes_FiltroPeloStatus_TrazAsPendentesComOPaciente()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var gravada = await GravarConversa(clinicaId, Inicio, nome: "Paciente Fictícia", solicitar: "Limpeza de pele");

        var pendentes = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/solicitacoes?status=Pendente", Cancelamento));
        var confirmadas = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/solicitacoes?status=Confirmada", Cancelamento));

        var solicitacao = Assert.Single(pendentes.GetProperty("itens").EnumerateArray());
        Assert.Equal("Limpeza de pele", solicitacao.GetProperty("procedimento").GetString());
        Assert.Equal("Tarde", solicitacao.GetProperty("periodo").GetString());
        Assert.Equal("2026-11-10", solicitacao.GetProperty("dataPreferida").GetString());
        Assert.Equal(gravada.ConversaId, solicitacao.GetProperty("conversaId").GetGuid());
        Assert.Equal("Paciente Fictícia", solicitacao.GetProperty("paciente").GetProperty("nome").GetString());
        Assert.Equal(0, confirmadas.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Handoffs_FiltroAbertos_SeparaOsQueAindaEstaoComAEquipe()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var aberto = await GravarConversa(clinicaId, Inicio, transferir: true);
        var fechado = await GravarConversa(clinicaId, Inicio.AddHours(1), transferir: true, devolver: true);

        var abertos = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/handoffs?abertos=true", Cancelamento));
        var fechados = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/handoffs?abertos=false", Cancelamento));
        var todos = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/handoffs", Cancelamento));

        var doAberto = Assert.Single(abertos.GetProperty("itens").EnumerateArray());
        Assert.Equal(aberto.ConversaId, doAberto.GetProperty("conversaId").GetGuid());
        Assert.Equal("Paciente quer remarcar.", doAberto.GetProperty("resumo").GetString());
        Assert.Equal(JsonValueKind.Null, doAberto.GetProperty("resolvidoEm").ValueKind);

        var doFechado = Assert.Single(fechados.GetProperty("itens").EnumerateArray());
        Assert.Equal(fechado.ConversaId, doFechado.GetProperty("conversaId").GetGuid());
        Assert.Equal("RecepcaoEncerrou", doFechado.GetProperty("resolvidoPor").GetString());

        Assert.Equal(2, todos.GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("pacientes")]
    [InlineData("conversas")]
    [InlineData("solicitacoes")]
    [InlineData("handoffs")]
    public async Task Listar_ClinicaDeOutroUsuario_Devolve403EAdminVe(string recurso)
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        var (_, daOutra) = await ClinicaComUsuario();
        await GravarConversa(clinicaId, Inicio, transferir: true, solicitar: "Peeling");
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        Assert.Equal(HttpStatusCode.Forbidden, (await daOutra.GetAsync($"/clinicas/{clinicaId}/{recurso}", Cancelamento)).StatusCode);
        Assert.Equal(1, (await Ler(await admin.GetAsync($"/clinicas/{clinicaId}/{recurso}", Cancelamento))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Listar_ClinicaInexistente_Devolve404()
    {
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/clinicas/{Guid.CreateVersion7()}/pacientes", Cancelamento)).StatusCode);
    }

    private sealed record ConversaDeTeste(Guid ConversaId, Guid PacienteId, string Telefone);

    /// <summary>Uma clínica nova e um usuário dela, já logado.</summary>
    private async Task<(Guid ClinicaId, HttpClient DaClinica)> ClinicaComUsuario()
    {
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        return (clinicaId, await ClientesAutenticados.DaClinicaAsync(postgres, clinicaId));
    }

    /// <summary>Um paciente novo com a conversa dele, começada em <paramref name="inicio"/>.</summary>
    private async Task<ConversaDeTeste> GravarConversa(
        Guid clinicaId,
        DateTimeOffset inicio,
        string? nome = null,
        string? interesse = null,
        int mensagens = 0,
        bool transferir = false,
        bool devolver = false,
        string? solicitar = null,
        string? resumo = null)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var telefone = "5563" + Random.Shared.NextInt64(900_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, inicio);
        if (nome is not null)
        {
            paciente.InformarNome(nome);
        }

        if (interesse is not null)
        {
            paciente.RegistrarInteresse(interesse);
        }

        var conversa = Conversa.Iniciar(paciente, inicio);
        conversa.RegistrarMensagemDoPaciente(inicio);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);

        for (var i = 1; i <= mensagens; i++)
        {
            contexto.Mensagens.Add(Mensagem.CriarRecebida(conversa, $"wamid.{Guid.NewGuid():N}", "text", $"Mensagem {i}", inicio.AddMinutes(i)));
        }

        if (solicitar is not null)
        {
            conversa.RegistrarPedidoDeAgendamento(inicio.AddMinutes(10));
            contexto.SolicitacoesAgendamento.Add(SolicitacaoAgendamento.Criar(
                paciente, conversa, solicitar, new DateOnly(2026, 11, 10), PeriodoDoDia.Tarde, null, inicio.AddMinutes(10)));
        }

        if (resumo is not null)
        {
            conversa.AtualizarResumo(resumo, inicio.AddMinutes(5));
        }

        if (transferir)
        {
            conversa.TransferirParaHumano("Pediu para falar com a recepção.", inicio.AddMinutes(20), "Paciente quer remarcar.");
        }

        if (devolver)
        {
            conversa.DevolverAoAgentePelaRecepcao(inicio.AddMinutes(30));
        }

        await contexto.SaveChangesAsync(Cancelamento);
        return new ConversaDeTeste(conversa.Id, paciente.Id, telefone);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta)
    {
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
    }
}
