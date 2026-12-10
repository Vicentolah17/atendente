using Atendente.Application;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Conversas;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Recepcao;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Conversas;

// A rotina de conversas inativas com o Postgres: acha as conversas com prazo vencido em todas
// as clínicas e aplica os prazos de cada uma no escopo da clínica dela.
[Collection(ApiCollection.Nome)]
public class ConversasInativasTests(ApiComPostgresFactory postgres)
{
    private readonly WhatsAppFalso _whatsApp = new();

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VerificarLote_ConversaRecente_NaoMuda()
    {
        var fila = await CriarFila();
        var conversaId = await NovaConversa(fila, "5563900000001");
        fila.Relogio.Avancar(TimeSpan.FromHours(23));

        Assert.Equal(0, await Verificador(fila).VerificarLoteAsync(Cancelamento));

        Assert.Equal(EstadoConversa.EmAtendimento, (await ConversaGravada(fila, conversaId)).Estado);
    }

    [Fact]
    public async Task VerificarLote_24HorasSemMensagem_EncerraEGravaATransicao()
    {
        var fila = await CriarFila();
        var conversaId = await NovaConversa(fila, "5563900000001");
        fila.Relogio.Avancar(TimeSpan.FromHours(24));

        Assert.Equal(1, await Verificador(fila).VerificarLoteAsync(Cancelamento));

        var conversa = await ConversaGravada(fila, conversaId);
        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
        Assert.Equal(MotivoTransicao.Inatividade, conversa.Transicoes.OrderBy(t => t.OcorreuEm).Last().Motivo);
        Assert.Equal(0, await Verificador(fila).VerificarLoteAsync(Cancelamento));
    }

    [Fact]
    public async Task VerificarLote_PassouOTempoLimiteComAEquipe_VoltaParaOAgenteEFechaOHandoff()
    {
        var fila = await CriarFila();
        var conversaId = await NovaConversa(fila, "5563900000001", transferir: true);
        var tempoLimite = Opcoes(fila).TempoLimiteDoHandoff;
        fila.Relogio.Avancar(tempoLimite - TimeSpan.FromSeconds(1));

        Assert.Equal(0, await Verificador(fila).VerificarLoteAsync(Cancelamento));

        fila.Relogio.Avancar(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await Verificador(fila).VerificarLoteAsync(Cancelamento));

        Assert.Equal(EstadoConversa.EmAtendimento, (await ConversaGravada(fila, conversaId)).Estado);
        var handoff = Assert.Single(await Handoffs(fila));
        Assert.Equal(fila.Relogio.GetUtcNow(), handoff.ResolvidoEm);
        Assert.Equal(MotivoTransicao.TempoLimiteDoHandoff, handoff.ResolvidoPor);
        Assert.Equal(SituacaoAvisoRecepcao.Cancelado, handoff.AvisoARecepcao);
    }

    [Fact]
    public async Task VerificarLote_HandoffFechado_NovaTransferenciaGravaOutroHandoff()
    {
        var fila = await CriarFila();
        await NovaConversa(fila, "5563900000001", transferir: true);
        fila.Relogio.Avancar(Opcoes(fila).TempoLimiteDoHandoff);
        await Verificador(fila).VerificarLoteAsync(Cancelamento);

        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var conversa = await contexto.Conversas.SingleAsync(Cancelamento);
            conversa.TransferirParaHumano("Pediu uma pessoa de novo.", fila.Relogio.GetUtcNow(), "Quer falar com a equipe.");
            await contexto.SaveChangesAsync(Cancelamento);
        }

        var handoffs = await Handoffs(fila);
        Assert.Equal(2, handoffs.Count);
        Assert.Single(handoffs, h => h.Aberto);
    }

    [Fact]
    public async Task VerificarLote_AvisoCanceladoAntesDeSair_RecepcaoNaoRecebe()
    {
        var fila = await CriarFila();
        await NovaConversa(fila, "5563900000001", transferir: true);
        fila.Relogio.Avancar(Opcoes(fila).TempoLimiteDoHandoff);
        await Verificador(fila).VerificarLoteAsync(Cancelamento);

        Assert.False(await fila.Servicos.GetRequiredService<ProcessadorDeAvisosDaRecepcao>().ProcessarProximoAsync(Cancelamento));
        Assert.Empty(_whatsApp.Templates);
    }

    [Fact]
    public async Task VerificarLote_MaisConversasQueOLote_TerminaNasVoltasSeguintes()
    {
        var fila = await CriarFila(tamanhoDoLote: 2);
        for (var i = 1; i <= 3; i++)
        {
            await NovaConversa(fila, $"556390000000{i}");
        }

        fila.Relogio.Avancar(TimeSpan.FromDays(1));

        Assert.Equal(2, await Verificador(fila).VerificarLoteAsync(Cancelamento));
        Assert.Equal(1, await Verificador(fila).VerificarLoteAsync(Cancelamento));
        Assert.Equal(0, await Verificador(fila).VerificarLoteAsync(Cancelamento));
    }

    [Fact]
    public async Task VerificarLote_DuasClinicas_CadaConversaMudaNaSuaClinica()
    {
        var fila = await CriarFila();
        var outraClinicaId = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, ClinicasDeTeste.NovoPhoneNumberId());
        var daClinica = await NovaConversa(fila, "5563900000001");
        var daOutra = await NovaConversa(fila, "5563900000001", outraClinicaId);
        fila.Relogio.Avancar(TimeSpan.FromDays(1));

        Assert.Equal(2, await Verificador(fila).VerificarLoteAsync(Cancelamento));

        var conversa = await ConversaGravada(fila, daClinica);
        var outra = await ConversaGravada(fila, daOutra, outraClinicaId);
        Assert.Equal(EstadoConversa.Encerrada, conversa.Estado);
        Assert.Equal(EstadoConversa.Encerrada, outra.Estado);
        Assert.Equal(fila.ClinicaId, conversa.Transicoes.Single(t => t.Motivo == MotivoTransicao.Inatividade).ClinicaId);
        Assert.Equal(outraClinicaId, outra.Transicoes.Single(t => t.Motivo == MotivoTransicao.Inatividade).ClinicaId);
    }

    private Task<FilaDeTeste> CriarFila(int? tamanhoDoLote = null) =>
        FilaDeTeste.CriarAsync(
            postgres,
            configuracaoExtra: tamanhoDoLote is { } lote
                ? new() { [$"{ConversasInativasOptions.Secao}:TamanhoDoLote"] = lote.ToString(System.Globalization.CultureInfo.InvariantCulture) }
                : null,
            configurar: services =>
            {
                services.AddApplication();
                services.AddSingleton<IWhatsAppGateway>(_whatsApp);
            });

    private static VerificadorDeConversasInativas Verificador(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<VerificadorDeConversasInativas>();

    private static ConversasInativasOptions Opcoes(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<IOptions<ConversasInativasOptions>>().Value;

    /// <summary>Conversa em que o paciente acabou de escrever; com transferir, já está com a equipe.</summary>
    private static async Task<Guid> NovaConversa(FilaDeTeste fila, string telefone, Guid? clinicaId = null, bool transferir = false)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = fila.Relogio.GetUtcNow();
        var paciente = Paciente.Registrar(telefone, OrigemContato.WhatsApp, agora);
        var conversa = Conversa.Iniciar(paciente, agora);
        conversa.RegistrarMensagemDoPaciente(agora);
        conversa.RegistrarNumeroDaClinica(WebhookDeTeste.PhoneNumberId);
        if (transferir)
        {
            conversa.TransferirParaHumano("Reclamação.", agora, "Paciente quer reclamar.");
        }

        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        await contexto.SaveChangesAsync(Cancelamento);

        return conversa.Id;
    }

    private static async Task<Conversa> ConversaGravada(FilaDeTeste fila, Guid conversaId, Guid? clinicaId = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .Conversas.AsNoTracking().Include(c => c.Transicoes).SingleAsync(c => c.Id == conversaId, Cancelamento);
    }

    private static async Task<List<Handoff>> Handoffs(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .Handoffs.AsNoTracking().ToListAsync(Cancelamento);
    }
}
