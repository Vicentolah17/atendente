using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Atendente.Application.Uso;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Acesso;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Relatorios;

// O relatório de novembro de 2026 de uma clínica em Palmas (UTC-3): o mês local vai de
// 01/11 03:00 UTC a 01/12 03:00 UTC. Os dados de teste ficam dos dois lados dessas bordas.
[Collection(ApiCollection.Nome)]
public class RelatorioMensalTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset InicioDeNovembro = new(2026, 11, 1, 3, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InicioDeDezembro = new(2026, 12, 1, 3, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Novembro_ContaSoOQueAconteceuNoMesLocalDaClinica()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();
        await GravarMovimentoAsync(clinicaId);
        await SomarUsoAsync(clinicaId);

        var relatorio = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/relatorios-mensais/2026/11", Cancelamento));

        Assert.Equal("2026-11-01", relatorio.GetProperty("mes").GetString());
        Assert.Equal("America/Araguaina", relatorio.GetProperty("fusoHorario").GetString());
        Assert.Equal(InicioDeNovembro, relatorio.GetProperty("inicio").GetDateTimeOffset());
        Assert.Equal(InicioDeDezembro, relatorio.GetProperty("fim").GetDateTimeOffset());
        Assert.Equal(2, relatorio.GetProperty("conversas").GetInt32());

        var leads = relatorio.GetProperty("leads");
        Assert.Equal(3, leads.GetProperty("novos").GetInt32());
        Assert.Equal(1, leads.GetProperty("qualificados").GetInt32());

        var agendamentos = relatorio.GetProperty("agendamentos");
        Assert.Equal(1, agendamentos.GetProperty("solicitados").GetInt32());
        Assert.Equal(1, agendamentos.GetProperty("pendentes").GetInt32());
        Assert.Equal(0, agendamentos.GetProperty("confirmados").GetInt32());

        var handoffs = relatorio.GetProperty("handoffs");
        Assert.Equal(2, handoffs.GetProperty("total").GetInt32());
        Assert.Equal(1, handoffs.GetProperty("peloAgente").GetInt32());
        Assert.Equal(1, handoffs.GetProperty("porFalhaNoAtendimento").GetInt32());
        Assert.Equal(0, handoffs.GetProperty("porLimiteDeGasto").GetInt32());
        Assert.Equal(1, handoffs.GetProperty("devolvidosPorTempoLimite").GetInt32());

        // Esperas de 8 s, 4 s e 14 s: a de 14 s responde a uma mensagem de outubro, enviada já em novembro.
        var tempo = relatorio.GetProperty("tempoDeResposta");
        Assert.Equal(3, tempo.GetProperty("respostas").GetInt32());
        Assert.Equal(8.7, tempo.GetProperty("mediaEmSegundos").GetDouble());

        var mensagens = relatorio.GetProperty("mensagens");
        Assert.Equal(4, mensagens.GetProperty("recebidas").GetInt32());
        Assert.Equal(3, mensagens.GetProperty("servico").GetInt32());
        Assert.Equal(1, mensagens.GetProperty("utilidade").GetInt32());
        Assert.Equal(4, mensagens.GetProperty("enviadas").GetInt32());

        var ia = relatorio.GetProperty("ia");
        Assert.Equal(1000, ia.GetProperty("tokensEntrada").GetInt64());
        Assert.Equal(200, ia.GetProperty("tokensSaida").GetInt64());
        Assert.Equal(0.012345m, ia.GetProperty("custoEstimadoUsd").GetDecimal());
    }

    [Fact]
    public async Task MesSemMovimento_TudoZeradoESemMedia()
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();

        var relatorio = await Ler(await daClinica.GetAsync($"/clinicas/{clinicaId}/relatorios-mensais/2026/1", Cancelamento));

        Assert.Equal(0, relatorio.GetProperty("conversas").GetInt32());
        Assert.Equal(0, relatorio.GetProperty("leads").GetProperty("novos").GetInt32());
        Assert.Equal(0, relatorio.GetProperty("tempoDeResposta").GetProperty("respostas").GetInt32());
        Assert.Equal(JsonValueKind.Null, relatorio.GetProperty("tempoDeResposta").GetProperty("mediaEmSegundos").ValueKind);
        Assert.Equal(0m, relatorio.GetProperty("ia").GetProperty("custoEstimadoUsd").GetDecimal());
    }

    [Theory]
    [InlineData("2026/13", "mes")]
    [InlineData("2026/0", "mes")]
    [InlineData("1999/11", "ano")]
    public async Task MesInvalido_Devolve400ComOCampo(string mes, string campo)
    {
        var (clinicaId, daClinica) = await ClinicaComUsuario();

        var resposta = await daClinica.GetAsync($"/clinicas/{clinicaId}/relatorios-mensais/{mes}", Cancelamento);

        Assert.Equal(HttpStatusCode.BadRequest, resposta.StatusCode);
        var erros = (await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento)).GetProperty("errors");
        Assert.True(erros.TryGetProperty(campo, out _));
    }

    [Fact]
    public async Task RelatorioDeOutraClinica_UsuarioDaClinicaRecebe403EAdminVe()
    {
        var (clinicaId, _) = await ClinicaComUsuario();
        var (_, daOutra) = await ClinicaComUsuario();
        using var admin = await ClientesAutenticados.AdminAsync(postgres);
        var rota = $"/clinicas/{clinicaId}/relatorios-mensais/2026/11";

        Assert.Equal(HttpStatusCode.Forbidden, (await daOutra.GetAsync(rota, Cancelamento)).StatusCode);
        Assert.Equal(clinicaId, (await Ler(await admin.GetAsync(rota, Cancelamento))).GetProperty("clinicaId").GetGuid());
    }

    private async Task<(Guid ClinicaId, HttpClient DaClinica)> ClinicaComUsuario()
    {
        var clinicaId = await ClinicasDeTeste.CadastrarAsync(postgres.Services, ClinicasDeTeste.NovoPhoneNumberId());
        return (clinicaId, await ClientesAutenticados.DaClinicaAsync(postgres, clinicaId));
    }

    /// <summary>Pacientes, mensagens, uma solicitação e dois handoffs, dos dois lados das bordas do mês.</summary>
    private async Task GravarMovimentoAsync(Guid clinicaId)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        // 31/10, 23:59:50 em Palmas: é de outubro. A resposta, já em novembro, entra no tempo de resposta.
        var (_, conversaDeOutubro) = NovoPaciente(contexto, InicioDeNovembro.AddSeconds(-10));
        Mensagens(contexto, conversaDeOutubro, InicioDeNovembro, (DirecaoMensagem.Entrada, -10), (DirecaoMensagem.Saida, 4));
        conversaDeOutubro.TransferirParaHumano("Falha no atendimento.", InicioDeNovembro.AddDays(2), origem: OrigemHandoff.FalhaNoAtendimento);

        // 01/11, 00:00 em Palmas: já é novembro. Qualificado e com pedido de agendamento.
        var (qualificado, conversaQualificada) = NovoPaciente(contexto, InicioDeNovembro);
        qualificado.InformarNome("Paciente Fictícia");
        qualificado.RegistrarInteresse("Limpeza de pele");
        Mensagens(
            contexto,
            conversaQualificada,
            InicioDeNovembro,
            (DirecaoMensagem.Entrada, 0),
            (DirecaoMensagem.Saida, 8),
            (DirecaoMensagem.Entrada, 60),
            (DirecaoMensagem.Entrada, 90),
            (DirecaoMensagem.Saida, 94));
        conversaQualificada.RegistrarPedidoDeAgendamento(InicioDeNovembro.AddDays(1));
        contexto.SolicitacoesAgendamento.Add(SolicitacaoAgendamento.Criar(
            qualificado, conversaQualificada, "Limpeza de pele", null, PeriodoDoDia.Manha, null, InicioDeNovembro.AddDays(1)));

        // Meio de novembro: passou para a equipe e voltou ao agente pelo tempo limite.
        var (_, conversaComEquipe) = NovoPaciente(contexto, InicioDeNovembro.AddDays(14));
        conversaComEquipe.TransferirParaHumano("Pediu para falar com a recepção.", InicioDeNovembro.AddDays(14).AddMinutes(5));
        conversaComEquipe.DevolverAoAgentePorTempoLimite(InicioDeNovembro.AddDays(14).AddHours(3));

        // 30/11, 23:59:58 em Palmas: a mensagem é de novembro, mas a resposta já é de dezembro.
        var (_, conversaDaVirada) = NovoPaciente(contexto, InicioDeDezembro.AddSeconds(-2));
        Mensagens(contexto, conversaDaVirada, InicioDeDezembro, (DirecaoMensagem.Entrada, -2), (DirecaoMensagem.Saida, 2));

        // 01/12, 00:00 em Palmas: é de dezembro.
        NovoPaciente(contexto, InicioDeDezembro);

        await contexto.SaveChangesAsync(Cancelamento);
    }

    /// <summary>O uso de novembro e um pouco de outubro, que não pode entrar no relatório.</summary>
    private async Task SomarUsoAsync(Guid clinicaId)
    {
        await using var escopo = postgres.CriarEscopoDaClinica(clinicaId);
        var registro = escopo.ServiceProvider.GetRequiredService<IRegistroDeUso>();
        var meioDeNovembro = InicioDeNovembro.AddDays(10);

        await registro.SomarAsync(
            IncrementoDeUso.DeConversaIniciada()
                + IncrementoDeUso.DeConversaIniciada()
                + IncrementoDeUso.DeMensagensRecebidas(4)
                + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico)
                + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico)
                + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Servico)
                + IncrementoDeUso.DeMensagemEnviada(CategoriaMeta.Utilidade)
                + IncrementoDeUso.DaIa(1000, 200, 50, 10, 0.012345m),
            meioDeNovembro,
            Cancelamento);
        await registro.SomarAsync(
            IncrementoDeUso.DeConversaIniciada() + IncrementoDeUso.DaIa(9999, 9999, 0, 0, 1m),
            InicioDeNovembro.AddSeconds(-1),
            Cancelamento);
    }

    private static (Paciente Paciente, Conversa Conversa) NovoPaciente(AppDbContext contexto, DateTimeOffset primeiroContato)
    {
        var telefone = "5563" + Random.Shared.NextInt64(900_000_000, 999_999_999).ToString(CultureInfo.InvariantCulture);
        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, primeiroContato);
        var conversa = Conversa.Iniciar(paciente, primeiroContato);
        conversa.RegistrarMensagemDoPaciente(primeiroContato);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        return (paciente, conversa);
    }

    /// <summary>Mensagens da conversa, cada uma a tantos segundos de <paramref name="referencia"/>.</summary>
    private static void Mensagens(
        AppDbContext contexto, Conversa conversa, DateTimeOffset referencia, params (DirecaoMensagem Direcao, int Segundos)[] mensagens)
    {
        foreach (var (direcao, segundos) in mensagens)
        {
            var quando = referencia.AddSeconds(segundos);
            var wamid = $"wamid.{Guid.NewGuid():N}";
            contexto.Mensagens.Add(direcao == DirecaoMensagem.Entrada
                ? Mensagem.CriarRecebida(conversa, wamid, "text", "Mensagem do paciente", quando)
                : Mensagem.CriarTextoEnviado(wamid, "Resposta do agente", quando, conversa));
        }
    }

    private static async Task<JsonElement> Ler(HttpResponseMessage resposta)
    {
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<JsonElement>(Cancelamento);
    }
}
