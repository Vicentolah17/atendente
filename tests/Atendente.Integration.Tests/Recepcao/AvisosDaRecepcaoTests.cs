using Atendente.Application;
using Atendente.Application.Operacao;
using Atendente.Application.Recepcao;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Recepcao;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Atendente.Integration.Tests.Recepcao;

// O worker de avisos com o Postgres: reserva o handoff pendente, envia o template pelo
// WhatsApp falso e grava o resultado no handoff, como faria em produção.
[Collection(ApiCollection.Nome)]
public class AvisosDaRecepcaoTests(ApiComPostgresFactory postgres)
{
    private const string TelefoneDaRecepcao = "5563900000099";

    private readonly WhatsAppFalso _whatsApp = new();

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ProcessarProximo_HandoffPendente_EnviaOTemplateEMarcaComoEnviado()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var handoffId = await AbrirHandoff(fila, resumo: "Paciente quer reclamar do atendimento.");

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        var (phoneNumberId, destinatario, template, wamid) = Assert.Single(_whatsApp.Templates);
        Assert.Equal(WebhookDeTeste.PhoneNumberId, phoneNumberId);
        Assert.Equal(TelefoneDaRecepcao, destinatario);
        Assert.Equal(AvisarRecepcao.NomeDoTemplate, template.Nome);
        Assert.Equal(AvisarRecepcao.IdiomaDoTemplate, template.Idioma);
        Assert.Equal(["Maria Fictícia", "+5563900000001", "limpeza de pele", "Paciente quer reclamar do atendimento."], template.ParametrosDoCorpo);

        var handoff = await Handoff(fila, handoffId);
        Assert.Equal(SituacaoAvisoRecepcao.Enviado, handoff.AvisoARecepcao);
        Assert.Equal(wamid, handoff.WamidDoAvisoARecepcao);
        Assert.Equal(fila.Relogio.GetUtcNow(), handoff.RecepcaoAvisadaEm);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);
        Assert.Equal(1, (await Uso(fila)).MensagensUtilidade);

        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.Single(_whatsApp.Templates);
    }

    [Fact]
    public async Task ProcessarProximo_SemAvisoPendente_DevolveFalse()
    {
        var fila = await CriarFila();

        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));
    }

    [Fact]
    public async Task ProcessarProximo_ClinicaSemTelefoneDaRecepcao_MarcaSemTelefoneSemEnviar()
    {
        var fila = await CriarFila();
        var handoffId = await AbrirHandoff(fila);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        Assert.Empty(_whatsApp.Templates);
        Assert.Equal(SituacaoAvisoRecepcao.SemTelefone, (await Handoff(fila, handoffId)).AvisoARecepcao);
        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.RecepcaoNaoAvisada, alerta.Tipo);
        Assert.Equal(fila.ClinicaId, alerta.ClinicaId);
        Assert.Equal("sem-telefone", alerta.Agrupador);
    }

    [Fact]
    public async Task ProcessarProximo_MetaFalha_TentaDeNovoSoDepoisDaEspera()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var handoffId = await AbrirHandoff(fila);
        var opcoes = fila.Servicos.GetRequiredService<IOptions<AvisosDaRecepcaoOptions>>().Value;
        _whatsApp.FalharTemplateCom = new FalhaNoEnvioException("A Meta não respondeu.");

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        var handoff = await Handoff(fila, handoffId);
        Assert.Equal(SituacaoAvisoRecepcao.Pendente, handoff.AvisoARecepcao);
        Assert.Equal(1, handoff.TentativasDeAvisoARecepcao);
        Assert.Equal("A Meta não respondeu.", handoff.UltimoErroDoAvisoARecepcao);
        Assert.Equal(fila.Relogio.GetUtcNow() + opcoes.EsperaInicial, handoff.ProximoAvisoARecepcaoEm);
        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.Empty(fila.Alertas.Recebidos);

        _whatsApp.FalharTemplateCom = null;
        fila.Relogio.Avancar(opcoes.EsperaInicial);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.Single(_whatsApp.Templates);
        handoff = await Handoff(fila, handoffId);
        Assert.Equal(SituacaoAvisoRecepcao.Enviado, handoff.AvisoARecepcao);
        Assert.Equal(2, handoff.TentativasDeAvisoARecepcao);
    }

    [Fact]
    public async Task ProcessarProximo_TemplateNaoAprovado_FalhaDeVezNaPrimeira()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var handoffId = await AbrirHandoff(fila);
        _whatsApp.FalharTemplateCom = new FalhaNoEnvioException("Template name does not exist in the translation", 132001);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        var handoff = await Handoff(fila, handoffId);
        Assert.Equal(SituacaoAvisoRecepcao.Falhou, handoff.AvisoARecepcao);
        Assert.Equal(1, handoff.TentativasDeAvisoARecepcao);
        Assert.Null(handoff.ProximoAvisoARecepcaoEm);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.RecepcaoNaoAvisada, alerta.Tipo);
        Assert.Contains(handoffId.ToString(), alerta.Detalhe, StringComparison.Ordinal);
        Assert.Contains("Template name does not exist", alerta.Detalhe, StringComparison.Ordinal);
        Assert.DoesNotContain("Maria", alerta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessarProximo_ErroForaDoEnvio_AvisoFicaReservadoAteOTempoLimite()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var handoffId = await AbrirHandoff(fila);
        var opcoes = fila.Servicos.GetRequiredService<IOptions<AvisosDaRecepcaoOptions>>().Value;
        _whatsApp.FalharTemplateCom = new InvalidOperationException("Erro inesperado.");

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        _whatsApp.FalharTemplateCom = null;
        fila.Relogio.Avancar(opcoes.TempoLimiteDoEnvio);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.Equal(SituacaoAvisoRecepcao.Enviado, (await Handoff(fila, handoffId)).AvisoARecepcao);
    }

    [Fact]
    public async Task ProcessarProximo_ConversaNoSegundoNumero_AvisoSaiPeloMesmoNumero()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var segundoNumero = ClinicasDeTeste.NovoPhoneNumberId();
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var clinica = await contexto.CarregarClinicaAtualAsync(Cancelamento);
            clinica.AdicionarNumeroWhatsApp(segundoNumero, "100000000000002", "token-protegido-ficticio");
            await contexto.SaveChangesAsync(Cancelamento);
        }

        await AbrirHandoff(fila, phoneNumberId: segundoNumero);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.Equal(segundoNumero, Assert.Single(_whatsApp.Templates).PhoneNumberId);
    }

    [Fact]
    public async Task ProcessarProximo_DuasClinicas_CadaAvisoSaiPeloNumeroEParaARecepcaoDaSuaClinica()
    {
        var fila = await CriarFila();
        await InformarTelefoneDaRecepcao(fila, TelefoneDaRecepcao);
        var numeroDaOutra = ClinicasDeTeste.NovoPhoneNumberId();
        var outraClinicaId = await ClinicasDeTeste.CadastrarAsync(fila.Servicos, numeroDaOutra);
        await InformarTelefoneDaRecepcao(fila, "5563900000088", outraClinicaId);
        await AbrirHandoff(fila);
        await AbrirHandoff(fila, clinicaId: outraClinicaId, phoneNumberId: numeroDaOutra);

        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.True(await Processador(fila).ProcessarProximoAsync(Cancelamento));
        Assert.False(await Processador(fila).ProcessarProximoAsync(Cancelamento));

        var envios = _whatsApp.Templates.Select(t => (t.PhoneNumberId, t.Destinatario)).ToList();
        Assert.Equal(2, envios.Count);
        Assert.Contains((WebhookDeTeste.PhoneNumberId, TelefoneDaRecepcao), envios);
        Assert.Contains((numeroDaOutra, "5563900000088"), envios);
    }

    private Task<FilaDeTeste> CriarFila() =>
        FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<IWhatsAppGateway>(_whatsApp);
        });

    private static ProcessadorDeAvisosDaRecepcao Processador(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<ProcessadorDeAvisosDaRecepcao>();

    private static async Task InformarTelefoneDaRecepcao(FilaDeTeste fila, string telefone, Guid? clinicaId = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var clinica = await contexto.CarregarClinicaAtualAsync(Cancelamento);
        clinica.InformarTelefoneDaRecepcao(telefone);
        await contexto.SaveChangesAsync(Cancelamento);
    }

    /// <summary>Paciente com nome e interesse, conversa no número dado e o handoff aberto agora.</summary>
    private static async Task<Guid> AbrirHandoff(
        FilaDeTeste fila, string? resumo = null, Guid? clinicaId = null, string? phoneNumberId = null)
    {
        await using var escopo = fila.CriarEscopoDaClinica(clinicaId);
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = fila.Relogio.GetUtcNow();
        var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, agora);
        paciente.InformarNome("Maria Fictícia");
        paciente.RegistrarInteresse("limpeza de pele");
        var conversa = Conversa.Iniciar(paciente, agora);
        conversa.RegistrarMensagemDoPaciente(agora);
        conversa.RegistrarNumeroDaClinica(phoneNumberId ?? WebhookDeTeste.PhoneNumberId);
        var handoff = conversa.TransferirParaHumano("Reclamação.", agora, resumo);
        contexto.Pacientes.Add(paciente);
        contexto.Conversas.Add(conversa);
        await contexto.SaveChangesAsync(Cancelamento);

        return handoff.Id;
    }

    private static async Task<Handoff> Handoff(FilaDeTeste fila, Guid handoffId)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .Handoffs.AsNoTracking().SingleAsync(h => h.Id == handoffId, Cancelamento);
    }

    private static async Task<Domain.Uso.UsoMensal> Uso(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>()
            .UsosMensais.AsNoTracking().SingleAsync(Cancelamento);
    }
}
