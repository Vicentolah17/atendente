using System.Text.Json;
using Atendente.Application.Agente.Ferramentas;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Agente;

// A ferramenta transferir_para_humano gravando no Postgres como no atendimento:
// a ferramenta altera a conversa e quem chamou grava tudo junto no fim.
[Collection(ApiCollection.Nome)]
public class TransferirParaHumanoTests(ApiComPostgresFactory postgres)
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 17, 30, 0, TimeSpan.Zero);

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Executar_ConversaComOAgente_GravaHandoffAbertoEConversaComAEquipe()
    {
        var fila = await ClinicaComPaciente();

        var json = await Executar(fila, new { motivo = "paciente pergunta sobre estacionamento", resumo = "Quer saber se a clínica tem estacionamento." });

        Assert.Equal("transferida", json.GetProperty("situacao").GetString());
        Assert.Equal(TransferirParaHumano.ProximoPasso, json.GetProperty("proximo_passo").GetString());
        var (conversa, handoffs) = await Gravados(fila);
        var handoff = Assert.Single(handoffs);
        Assert.Equal(fila.ClinicaId, handoff.ClinicaId);
        Assert.Equal(conversa.Id, handoff.ConversaId);
        Assert.Equal("paciente pergunta sobre estacionamento", handoff.Motivo);
        Assert.Equal("Quer saber se a clínica tem estacionamento.", handoff.Resumo);
        Assert.Equal(EstadoConversa.AguardandoHumano, conversa.Estado);
        Assert.Equal(Agora, conversa.TransferidaParaHumanoEm);
    }

    [Fact]
    public async Task Executar_DuasVezesNoMesmoAtendimento_UmHandoffSo()
    {
        var fila = await ClinicaComPaciente();

        var json = await Executar(
            fila,
            new { motivo = "reclamação", resumo = "Paciente quer reclamar." },
            new { motivo = "reclamação", resumo = "Paciente quer reclamar." });

        Assert.Equal("ja_estava_com_a_equipe", json.GetProperty("situacao").GetString());
        Assert.Single((await Gravados(fila)).Handoffs);
    }

    [Fact]
    public async Task Gravar_DuasTransferenciasAoMesmoTempo_SoUmaGrava()
    {
        var fila = await ClinicaComPaciente();
        await using var escopoA = fila.CriarEscopoDaClinica();
        await using var escopoB = fila.CriarEscopoDaClinica();
        var contextoA = escopoA.ServiceProvider.GetRequiredService<AppDbContext>();
        var contextoB = escopoB.ServiceProvider.GetRequiredService<AppDbContext>();
        var conversaA = await contextoA.Conversas.SingleAsync(Cancelamento);
        var conversaB = await contextoB.Conversas.SingleAsync(Cancelamento);

        conversaA.TransferirParaHumano("reclamação", Agora);
        conversaB.TransferirParaHumano("outro motivo", Agora);
        await contextoA.SaveChangesAsync(Cancelamento);

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => contextoB.SaveChangesAsync(Cancelamento));
        Assert.Equal("reclamação", Assert.Single((await Gravados(fila)).Handoffs).Motivo);
    }

    [Fact]
    public async Task Executar_EntradaIncompletaOuLongaDemais_LancaEntradaInvalidaSemTransferir()
    {
        var fila = await ClinicaComPaciente();

        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(fila, new { resumo = "Paciente quer reclamar." }));
        await Assert.ThrowsAsync<EntradaInvalidaException>(() => Executar(fila, new { motivo = "reclamação" }));
        await Assert.ThrowsAsync<EntradaInvalidaException>(
            () => Executar(fila, new { motivo = "reclamação", resumo = new string('a', Handoff.TamanhoMaximoResumo + 1) }));

        var (conversa, handoffs) = await Gravados(fila);
        Assert.Empty(handoffs);
        Assert.Equal(EstadoConversa.EmAtendimento, conversa.Estado);
    }

    private async Task<FilaDeTeste> ClinicaComPaciente()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);

        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, Agora);
        var conversa = Conversa.Iniciar(paciente, Agora);
        conversa.RegistrarMensagemDoPaciente(Agora);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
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
        var ferramenta = escopo.ServiceProvider.GetServices<IFerramentaDoAgente>().Single(f => f.Definicao.Nome == TransferirParaHumano.Nome);

        var resultado = string.Empty;
        foreach (var entrada in entradas)
        {
            resultado = await ferramenta.ExecutarAsync(JsonSerializer.SerializeToElement(entrada), atendimento, Cancelamento);
        }

        await contexto.SaveChangesAsync(Cancelamento);
        return JsonDocument.Parse(resultado).RootElement.Clone();
    }

    private static async Task<(Conversa Conversa, List<Handoff> Handoffs)> Gravados(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return (
            await contexto.Conversas.AsNoTracking().SingleAsync(Cancelamento),
            await contexto.Handoffs.AsNoTracking().ToListAsync(Cancelamento));
    }
}
