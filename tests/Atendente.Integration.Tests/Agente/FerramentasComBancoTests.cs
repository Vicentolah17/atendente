using System.Text.Json;
using Atendente.Application.Agente;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agente;

// As ferramentas que leem o banco, com Postgres e o filtro de clínica de verdade.
[Collection(ApiCollection.Nome)]
public class FerramentasComBancoTests(ApiComPostgresFactory postgres)
{
    // Quarta-feira, 09/12/2026, 17:30 em UTC: 14:30 em Palmas.
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddApplication_ComInfrastructure_ResolveAsSeisFerramentasEOLoop()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configuracaoExtra: new() { ["Llm:ApiKey"] = "chave-anthropic-ficticia" });
        await using var escopo = fila.CriarEscopoDaClinica();

        var loop = escopo.ServiceProvider.GetRequiredService<LoopDeFerramentas>();

        Assert.Equal(
            [BuscarProcedimentos.Nome, ConsultarHorarios.Nome, ConsultarInformacoesClinica.Nome, AtualizarDadosPaciente.Nome, SolicitarAgendamento.Nome, TransferirParaHumano.Nome],
            loop.Ferramentas.Select(f => f.Nome));
    }

    [Fact]
    public async Task BuscarProcedimentos_Termo_EncontraPeloNomeComPrecoDescricaoEDuracao()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo = "limpeza de pele" });

        var procedimento = Assert.Single(json.GetProperty("procedimentos").EnumerateArray());
        Assert.Equal("Limpeza de pele", procedimento.GetProperty("nome").GetString());
        Assert.Equal("Limpeza profunda com extração.", procedimento.GetProperty("descricao").GetString());
        Assert.Equal("R$ 150,00", procedimento.GetProperty("preco").GetString());
        Assert.Equal(60, procedimento.GetProperty("duracao_em_minutos").GetInt32());
    }

    [Theory]
    [InlineData("avaliacao", "Avaliação estética")]
    [InlineData("PEELING", "Peeling químico")]
    [InlineData("quimico", "Peeling químico")]
    [InlineData("limpezas", "Limpeza de pele")]
    [InlineData("extração", "Limpeza de pele")]
    public async Task BuscarProcedimentos_SemAcentoMaiusculaPluralOuDescricao_Encontra(string termo, string esperado)
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo });

        Assert.Contains(esperado, Nomes(json));
    }

    [Fact]
    public async Task BuscarProcedimentos_TiposDePreco_VemEscritosParaOPaciente()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { });

        var precos = json.GetProperty("procedimentos").EnumerateArray()
            .ToDictionary(p => p.GetProperty("nome").GetString()!, p => p.GetProperty("preco").GetString());
        Assert.Equal("a partir de R$ 1.250,00", precos["Peeling químico"]);
        Assert.StartsWith("sob avaliação", precos["Preenchimento labial"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuscarProcedimentos_SemTermo_ListaSoOsAtivosEmOrdemAlfabetica()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo = (string?)null });

        Assert.Equal(["Avaliação estética", "Limpeza de pele", "Peeling químico", "Preenchimento labial"], Nomes(json));
        Assert.Equal(4, json.GetProperty("encontrados").GetInt32());
    }

    [Fact]
    public async Task BuscarProcedimentos_ProcedimentoDeOutraClinica_NuncaAparece()
    {
        var fila = await ClinicaComCatalogo();
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());
        await Gravar(fila, outraClinica, contexto =>
            contexto.Procedimentos.Add(Procedimento.Criar("Limpeza de pele premium", null, Preco.Fixo(990m), 90)));

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo = "limpeza" });

        Assert.Equal(["Limpeza de pele"], Nomes(json));
    }

    [Fact]
    public async Task BuscarProcedimentos_NadaEncontrado_ListaVaziaComAvisoParaNaoInventar()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo = "harmonização" });

        Assert.Empty(Nomes(json));
        Assert.Contains("Não invente", json.GetProperty("observacao").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuscarProcedimentos_SoParteDasPalavras_DevolveOsParecidosComAviso()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, BuscarProcedimentos.Nome, new { termo = "limpeza facial" });

        Assert.Equal(["Limpeza de pele"], Nomes(json));
        Assert.Contains("parte delas", json.GetProperty("observacao").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuscarProcedimentos_TermoQueNaoETexto_LancaEntradaInvalida()
    {
        var fila = await ClinicaComCatalogo();

        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(fila, BuscarProcedimentos.Nome, new { termo = 42 }));
    }

    [Fact]
    public async Task ConsultarHorarios_HorariosCadastrados_DevolveASemanaEAbertaAgora()
    {
        var fila = await ClinicaComCatalogo();

        var json = await Executar(fila, ConsultarHorarios.Nome, new { });

        Assert.Equal("quarta-feira, 09/12/2026 às 14:30", json.GetProperty("agora").GetString());
        Assert.True(json.GetProperty("aberta_agora").GetBoolean());
        var dias = json.GetProperty("dias").EnumerateArray()
            .ToDictionary(d => d.GetProperty("dia").GetString()!, d => d.GetProperty("horario").GetString());
        Assert.Equal(7, dias.Count);
        Assert.Equal("segunda-feira", dias.Keys.First());
        Assert.Equal("08:00 às 12:00 e 13:30 às 18:00", dias["quarta-feira"]);
        Assert.Equal("08:00 às 12:00", dias["sábado"]);
        Assert.Equal("fechada", dias["domingo"]);
    }

    [Fact]
    public async Task ConsultarHorarios_NoAlmoco_DizQueEstaFechadaAgora()
    {
        var fila = await ClinicaComCatalogo();

        // 15:45 UTC = 12:45 em Palmas, entre as duas faixas da quarta.
        var json = await Executar(fila, ConsultarHorarios.Nome, new { }, new DateTimeOffset(2026, 12, 9, 15, 45, 0, TimeSpan.Zero));

        Assert.False(json.GetProperty("aberta_agora").GetBoolean());
    }

    [Fact]
    public async Task ConsultarHorarios_SoOutraClinicaTemHorario_AvisaQueNaoHaCadastro()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var outraClinica = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());
        await Gravar(fila, outraClinica, contexto =>
            contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(DayOfWeek.Wednesday, new TimeOnly(7, 0), new TimeOnly(19, 0))));

        var json = await Executar(fila, ConsultarHorarios.Nome, new { });

        Assert.False(json.TryGetProperty("dias", out _));
        Assert.Contains("Não invente", json.GetProperty("observacao").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AtualizarDadosPaciente_DepoisDeGravar_VoltaDoBancoComInteresseEUrgencia()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
        await Gravar(fila, fila.ClinicaId, contexto => contexto.Pacientes.Add(paciente));

        // Como o agente fará: lê o paciente, a ferramenta altera, e o atendimento grava no fim.
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var lido = await contexto.Pacientes.SingleAsync(Cancelamento);
            var atendimento = new ContextoDasFerramentas(
                await contexto.Clinicas.SingleAsync(c => c.Id == fila.ClinicaId, Cancelamento), lido, Conversa.Iniciar(lido, Agora), Agora);
            var ferramenta = Ferramenta(escopo, AtualizarDadosPaciente.Nome);

            await ferramenta.ExecutarAsync(
                JsonSerializer.SerializeToElement(new { nome = "Maria Fictícia", interesse = "limpeza de pele", urgencia = "alta" }),
                atendimento,
                Cancelamento);
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await using var leitura = fila.CriarEscopoDaClinica();
        var gravado = await leitura.ServiceProvider.GetRequiredService<AppDbContext>().Pacientes.SingleAsync(Cancelamento);
        Assert.Equal("Maria Fictícia", gravado.Nome);
        Assert.Equal("limpeza de pele", gravado.Interesse);
        Assert.Equal(Urgencia.Alta, gravado.Urgencia);
        Assert.Equal(EtapaFunil.Qualificado, gravado.EtapaNoFunil);
    }

    private async Task<FilaDeTeste> ClinicaComCatalogo()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        var inativo = Procedimento.Criar("Limpeza de pele antiga", null, Preco.Fixo(100m), 60);
        inativo.Desativar();

        await Gravar(fila, fila.ClinicaId, contexto =>
        {
            contexto.Procedimentos.AddRange(
                Procedimento.Criar("Limpeza de pele", "Limpeza profunda com extração.", Preco.Fixo(150m), 60),
                Procedimento.Criar("Peeling químico", null, Preco.APartirDe(1_250m), 45),
                Procedimento.Criar("Preenchimento labial", null, Preco.SobAvaliacao(), null),
                Procedimento.Criar("Avaliação estética", null, Preco.Fixo(80m), 30),
                inativo);

            foreach (var dia in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday })
            {
                contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(dia, new TimeOnly(13, 30), new TimeOnly(18, 0)));
                contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(dia, new TimeOnly(8, 0), new TimeOnly(12, 0)));
            }

            contexto.HorariosFuncionamento.Add(HorarioFuncionamento.Criar(DayOfWeek.Saturday, new TimeOnly(8, 0), new TimeOnly(12, 0)));
        });

        return fila;
    }

    private static async Task<JsonElement> Executar(FilaDeTeste fila, string nome, object entrada, DateTimeOffset? agora = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinica = await contexto.Clinicas.SingleAsync(c => c.Id == fila.ClinicaId, Cancelamento);
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
        var atendimento = new ContextoDasFerramentas(clinica, paciente, Conversa.Iniciar(paciente, Agora), agora ?? Agora);

        var resultado = await Ferramenta(escopo, nome).ExecutarAsync(JsonSerializer.SerializeToElement(entrada), atendimento, Cancelamento);

        return JsonDocument.Parse(resultado).RootElement.Clone();
    }

    private static IFerramentaDoAgente Ferramenta(AsyncServiceScope escopo, string nome) =>
        escopo.ServiceProvider.GetServices<IFerramentaDoAgente>().Single(f => f.Definicao.Nome == nome);

    private static List<string?> Nomes(JsonElement json) =>
        [.. json.GetProperty("procedimentos").EnumerateArray().Select(p => p.GetProperty("nome").GetString())];

    private static async Task Gravar(FilaDeTeste fila, Guid clinicaId, Action<AppDbContext> alterar)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        alterar(contexto);
        await contexto.SaveChangesAsync(Cancelamento);
    }
}
