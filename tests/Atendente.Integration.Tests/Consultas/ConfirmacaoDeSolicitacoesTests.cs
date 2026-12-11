using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Acesso;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Consultas;

// A recepção confirma ou cancela os pedidos de agendamento que o agente registrou.
[Collection(ApiCollection.Nome)]
public class ConfirmacaoDeSolicitacoesTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 2, 13, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Confirmar_UsuarioDaClinica_ConfirmaEDevolveOPedidoComOPaciente()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var solicitacaoId = await GravarPedido(clinicaId);

        var resposta = await daClinica.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{solicitacaoId}/confirmar", null, Cancelamento);

        var confirmada = await Ler(resposta);
        Assert.Equal(solicitacaoId, confirmada.GetProperty("id").GetGuid());
        Assert.Equal("Confirmada", confirmada.GetProperty("status").GetString());
        Assert.Equal("Paciente Fictícia", confirmada.GetProperty("paciente").GetProperty("nome").GetString());
        Assert.True(confirmada.GetProperty("atualizadaEm").GetDateTimeOffset() > Inicio);

        var pendentes = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/solicitacoes?status=Pendente", Cancelamento));
        var confirmadas = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/solicitacoes?status=Confirmada", Cancelamento));
        Assert.Equal(0, pendentes.GetProperty("total").GetInt32());
        Assert.Equal(1, confirmadas.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Cancelar_Admin_Cancela()
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        var solicitacaoId = await GravarPedido(clinicaId);
        using var admin = await ClientesAutenticados.AdminAsync(postgres);

        var cancelada = await Ler(await admin.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{solicitacaoId}/cancelar", null, Cancelamento));

        Assert.Equal("Cancelada", cancelada.GetProperty("status").GetString());
        Assert.Equal(StatusSolicitacao.Cancelada, (await Buscar(clinicaId, solicitacaoId)).Status);
    }

    [Theory]
    [InlineData("confirmar")]
    [InlineData("cancelar")]
    public async Task Concluir_PedidoJaCancelado_Devolve409ENaoMuda(string acao)
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        var solicitacaoId = await GravarPedido(clinicaId);
        await Ler(await daClinica.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{solicitacaoId}/cancelar", null, Cancelamento));

        var resposta = await daClinica.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{solicitacaoId}/{acao}", null, Cancelamento);

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
        Assert.Contains("Cancelada", (await Ler(resposta, garantirSucesso: false)).GetProperty("title").GetString(), StringComparison.Ordinal);
        Assert.Equal(StatusSolicitacao.Cancelada, (await Buscar(clinicaId, solicitacaoId)).Status);
    }

    [Fact]
    public async Task Confirmar_PedidoDeOutraClinica_Devolve404E403()
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        var (outraId, daOutra) = await ClinicaComUsuario();
        var solicitacaoId = await GravarPedido(clinicaId);

        // Pela rota da própria clínica, o filtro global esconde o pedido; pela rota da outra, o acesso é negado.
        var pelaPropria = await daOutra.PostAsync($"/clinicas/{outraId}/solicitacoes/{solicitacaoId}/confirmar", null, Cancelamento);
        var pelaOutra = await daOutra.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{solicitacaoId}/confirmar", null, Cancelamento);

        Assert.Equal(HttpStatusCode.NotFound, pelaPropria.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, pelaOutra.StatusCode);
        Assert.Equal(StatusSolicitacao.Pendente, (await Buscar(clinicaId, solicitacaoId)).Status);
    }

    [Fact]
    public async Task Confirmar_PedidoInexistente_Devolve404()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();

        var resposta = await daClinica.PostAsync($"/clinicas/{clinicaId}/solicitacoes/{Guid.CreateVersion7()}/confirmar", null, Cancelamento);

        Assert.Equal(HttpStatusCode.NotFound, resposta.StatusCode);
    }

    [Fact]
    public async Task Confirmar_AgenteMudouOPedidoAoMesmoTempo_QuemGravaPorUltimoRecebeConflito()
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        var solicitacaoId = await GravarPedido(clinicaId);

        await using var daRecepcao = postgres.CriarEscopoDaClinica(clinicaId);
        await using var doAgente = postgres.CriarEscopoDaClinica(clinicaId);
        var recepcao = daRecepcao.ServiceProvider.GetRequiredService<AppDbContext>();
        var agente = doAgente.ServiceProvider.GetRequiredService<AppDbContext>();
        var lidaPelaRecepcao = await recepcao.SolicitacoesAgendamento.SingleAsync(s => s.Id == solicitacaoId, Cancelamento);
        var lidaPeloAgente = await agente.SolicitacoesAgendamento.SingleAsync(s => s.Id == solicitacaoId, Cancelamento);

        lidaPeloAgente.AlterarPreferencia(new DateOnly(2026, 11, 12), PeriodoDoDia.Manha, null, Inicio.AddHours(1));
        await agente.SaveChangesAsync(Cancelamento);

        lidaPelaRecepcao.Confirmar(Inicio.AddHours(1));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => recepcao.SaveChangesAsync(Cancelamento));
        Assert.Equal(StatusSolicitacao.Pendente, (await Buscar(clinicaId, solicitacaoId)).Status);
    }

    /// <summary>Uma clínica nova e um usuário dela, já logado.</summary>
    private async Task<(Guid ClinicaId, HttpClient DaClinica)> ClinicaComUsuario()
    {
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        return (clinicaId, await ClientesAutenticados.DaClinicaAsync(postgres, clinicaId));
    }

    /// <summary>Um paciente novo, com a conversa e um pedido pendente feito pelo agente.</summary>
    private async Task<Guid> GravarPedido(Guid clinicaId)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var telefone = "5563" + Random.Shared.NextInt64(900_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, Inicio);
        paciente.InformarNome("Paciente Fictícia");
        var conversa = Conversa.Iniciar(paciente, Inicio);
        conversa.RegistrarMensagemDoPaciente(Inicio);
        conversa.RegistrarPedidoDeAgendamento(Inicio.AddMinutes(10));
        var solicitacao = SolicitacaoAgendamento.Criar(
            paciente, conversa, "Limpeza de pele", new DateOnly(2026, 11, 10), PeriodoDoDia.Tarde, null, Inicio.AddMinutes(10));

        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        contexto.SolicitacoesAgendamento.Add(solicitacao);
        await contexto.SaveChangesAsync(Cancelamento);

        return solicitacao.Id;
    }

    private async Task<SolicitacaoAgendamento> Buscar(Guid clinicaId, Guid solicitacaoId)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().SolicitacoesAgendamento.AsNoTracking()
            .SingleAsync(s => s.Id == solicitacaoId, Cancelamento);
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta, bool garantirSucesso = true)
    {
        if (garantirSucesso)
        {
            resposta.EnsureSuccessStatusCode();
        }

        return await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
    }
}
