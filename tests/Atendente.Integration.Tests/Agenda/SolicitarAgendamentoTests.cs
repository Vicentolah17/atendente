using System.Text.Json;
using Atendente.Application.Agenda;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Domain.Agendamento;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agenda;

// A ferramenta solicitar_agendamento com a agenda padrão, gravando no Postgres como no atendimento:
// a ferramenta altera as entidades e quem chamou grava tudo junto no fim.
[Collection(ApiCollection.Nome)]
public class SolicitarAgendamentoTests(ApiComPostgresFactory postgres)
{
    // Quarta-feira, 09/12/2026, 17:30 em UTC: 14:30 em Palmas.
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Executar_PedidoNovo_GravaPendenteEAvancaConversaEFunil()
    {
        var fila = await ClinicaComPaciente();

        var json = await Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = "2026-12-15", periodo = "tarde", observacao = "Depois das 15h" });

        Assert.Equal("registrado", json.GetProperty("situacao").GetString());
        Assert.Equal("terça-feira, 15/12/2026", json.GetProperty("data_preferida").GetString());
        Assert.Equal("tarde", json.GetProperty("periodo").GetString());
        Assert.Equal(SolicitacaoAgenda.ProximoPasso, json.GetProperty("proximo_passo").GetString());

        var (paciente, conversa, solicitacoes) = await Gravados(fila);
        var solicitacao = Assert.Single(solicitacoes);
        Assert.Equal(StatusSolicitacao.Pendente, solicitacao.Status);
        Assert.Equal(fila.ClinicaId, solicitacao.ClinicaId);
        Assert.Equal(paciente.Id, solicitacao.PacienteId);
        Assert.Equal(conversa.Id, solicitacao.ConversaId);
        Assert.Equal("Limpeza de pele", solicitacao.Procedimento);
        Assert.Equal(new DateOnly(2026, 12, 15), solicitacao.DataPreferida);
        Assert.Equal(PeriodoDoDia.Tarde, solicitacao.Periodo);
        Assert.Equal("Depois das 15h", solicitacao.Observacao);
        Assert.Equal(EstadoConversa.AgendamentoSolicitado, conversa.Estado);
        Assert.Equal(EtapaFunil.AgendamentoSolicitado, paciente.EtapaNoFunil);
    }

    [Fact]
    public async Task Executar_SemDiaNemPeriodo_GravaEmAberto()
    {
        var fila = await ClinicaComPaciente();

        var json = await Executar(fila, new { procedimento = "Avaliação estética" });

        Assert.Equal("qualquer dia", json.GetProperty("data_preferida").GetString());
        Assert.Equal("qualquer período", json.GetProperty("periodo").GetString());
        var solicitacao = Assert.Single((await Gravados(fila)).Solicitacoes);
        Assert.Null(solicitacao.DataPreferida);
        Assert.Null(solicitacao.Periodo);
    }

    [Fact]
    public async Task Executar_MesmoPedidoDeNovo_NaoDuplica()
    {
        var fila = await ClinicaComPaciente();
        var pedido = new { procedimento = "Limpeza de pele", data_preferida = "2026-12-15", periodo = "tarde" };
        await Executar(fila, pedido);

        var json = await Executar(fila, new { procedimento = "limpeza de pele ", data_preferida = "2026-12-15", periodo = "tarde" });

        Assert.Equal("ja_estava_registrado", json.GetProperty("situacao").GetString());
        Assert.Single((await Gravados(fila)).Solicitacoes);
    }

    [Fact]
    public async Task Executar_MesmoProcedimentoOutroDia_AtualizaOPedido()
    {
        var fila = await ClinicaComPaciente();
        await Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = "2026-12-15", periodo = "tarde" });

        var json = await Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = "2026-12-17", periodo = "manha" });

        Assert.Equal("preferencia_atualizada", json.GetProperty("situacao").GetString());
        var solicitacao = Assert.Single((await Gravados(fila)).Solicitacoes);
        Assert.Equal(new DateOnly(2026, 12, 17), solicitacao.DataPreferida);
        Assert.Equal(PeriodoDoDia.Manha, solicitacao.Periodo);
    }

    [Fact]
    public async Task Executar_DuasVezesNoMesmoAtendimento_UmPedidoSo()
    {
        var fila = await ClinicaComPaciente();

        await Executar(
            fila,
            new { procedimento = "Limpeza de pele", periodo = "tarde" },
            new { procedimento = "Limpeza de pele", periodo = "manha" });

        var solicitacao = Assert.Single((await Gravados(fila)).Solicitacoes);
        Assert.Equal(PeriodoDoDia.Manha, solicitacao.Periodo);
    }

    [Fact]
    public async Task Executar_OutroProcedimento_PedidoSeparado()
    {
        var fila = await ClinicaComPaciente();
        await Executar(fila, new { procedimento = "Limpeza de pele" });

        await Executar(fila, new { procedimento = "Peeling químico" });

        var (_, conversa, solicitacoes) = await Gravados(fila);
        Assert.Equal(["Limpeza de pele", "Peeling químico"], solicitacoes.Select(s => s.Procedimento).Order());
        Assert.Equal(EstadoConversa.AgendamentoSolicitado, conversa.Estado);
    }

    [Theory]
    [InlineData("2026-12-13", null, "não abre domingo, 13/12/2026")]
    [InlineData("2026-12-12", "tarde", "não atende sábado, 12/12/2026 à tarde")]
    [InlineData(null, "noite", "não atende à noite em nenhum dia")]
    public async Task Executar_ClinicaFechadaNoDiaOuPeriodo_PedeOutroHorarioSemGravar(string? data, string? periodo, string esperado)
    {
        var fila = await ClinicaComPaciente();

        var erro = await Assert.ThrowsAsync<EntradaInvalidaException>(
            () => Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = data, periodo }));

        Assert.Contains(esperado, erro.Message, StringComparison.Ordinal);
        Assert.Contains(ConsultarHorarios.Nome, erro.Message, StringComparison.Ordinal);
        Assert.Empty((await Gravados(fila)).Solicitacoes);
    }

    [Fact]
    public async Task Executar_ClinicaSemHorariosCadastrados_AceitaQualquerDia()
    {
        var fila = await ClinicaComPaciente(comHorarios: false);

        await Executar(fila, new { procedimento = "Avaliação", data_preferida = "2026-12-13", periodo = "noite" });

        Assert.Single((await Gravados(fila)).Solicitacoes);
    }

    [Theory]
    [InlineData("2026-12-08", "já passou")]
    [InlineData("2027-06-30", "longe demais")]
    [InlineData("15/12/2026", "AAAA-MM-DD")]
    public async Task Executar_DataInvalida_ExplicaOProblema(string data, string esperado)
    {
        var fila = await ClinicaComPaciente();

        var erro = await Assert.ThrowsAsync<EntradaInvalidaException>(
            () => Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = data }));

        Assert.Contains(esperado, erro.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Executar_Hoje_Aceita()
    {
        var fila = await ClinicaComPaciente();

        await Executar(fila, new { procedimento = "Limpeza de pele", data_preferida = "2026-12-09", periodo = "tarde" });

        Assert.Single((await Gravados(fila)).Solicitacoes);
    }

    [Fact]
    public async Task Executar_EntradaIncompletaOuForaDoCombinado_LancaEntradaInvalida()
    {
        var fila = await ClinicaComPaciente();

        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(fila, new { periodo = "tarde" }));
        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(fila, new { procedimento = "Avaliação", periodo = "madrugada" }));
        await Assert.ThrowsAsync<EntradaInvalidaException>(
            () => Executar(fila, new { procedimento = new string('a', SolicitacaoAgendamento.TamanhoMaximoProcedimento + 1) }));
        await Assert.ThrowsAsync<EntradaInvalidaException>(
            () => Executar(fila, new { procedimento = "Avaliação", observacao = new string('a', SolicitacaoAgendamento.TamanhoMaximoObservacao + 1) }));
        Assert.Empty((await Gravados(fila)).Solicitacoes);
    }

    private async Task<FilaDeTeste> ClinicaComPaciente(bool comHorarios = true)
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);

        if (comHorarios)
        {
            // Segunda a sexta, 8h às 12h e 13h30 às 18h; sábado só de manhã.
            foreach (var dia in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            {
                contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(dia, new TimeOnly(8, 0), new TimeOnly(12, 0)));
                contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(dia, new TimeOnly(13, 30), new TimeOnly(18, 0)));
            }

            contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(DayOfWeek.Saturday, new TimeOnly(8, 0), new TimeOnly(12, 0)));
        }

        await contexto.SaveChangesAsync(Cancelamento);
        return fila;
    }

    /// <summary>Um atendimento: as chamadas da ferramenta em sequência e a gravação no fim. Devolve o último resultado.</summary>
    private static async Task<JsonElement> Executar(FilaDeTeste fila, params object[] entradas)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinica = await contexto.CarregarClinicaAtualAsync(Cancelamento);
        var paciente = await contexto.Pacientes.SingleAsync(Cancelamento);
        var conversa = await contexto.Conversas.SingleAsync(Cancelamento);
        var atendimento = new ContextoDasFerramentas(clinica, paciente, conversa, Agora);
        var ferramenta = escopo.ServiceProvider.GetServices<IFerramentaDoAgente>().Single(f => f.Definicao.Nome == SolicitarAgendamento.Nome);

        var resultado = string.Empty;
        foreach (var entrada in entradas)
        {
            resultado = await ferramenta.ExecutarAsync(JsonSerializer.SerializeToElement(entrada), atendimento, Cancelamento);
        }

        await contexto.SaveChangesAsync(Cancelamento);
        return JsonDocument.Parse(resultado).RootElement.Clone();
    }

    private static async Task<(Paciente Paciente, Conversa Conversa, List<SolicitacaoAgendamento> Solicitacoes)> Gravados(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return (
            await contexto.Pacientes.AsNoTracking().SingleAsync(Cancelamento),
            await contexto.Conversas.AsNoTracking().SingleAsync(Cancelamento),
            await contexto.SolicitacoesAgendamento.AsNoTracking().ToListAsync(Cancelamento));
    }
}
