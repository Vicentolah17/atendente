using Atendente.Application;
using Atendente.Application.Agente;
using Atendente.Application.Ia;
using Atendente.Application.Mensageria;
using Atendente.Application.Operacao;
using Atendente.Application.Persistencia;
using Atendente.Application.Uso;
using Atendente.Application.WhatsApp;
using Atendente.Domain.Atendimento;
using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Domain.Uso;
using Atendente.Integration.Tests.Agente;
using Atendente.Integration.Tests.Mensageria;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Uso;

// Os limites de uso no atendimento de verdade; só a IA e o WhatsApp são falsos.
// FilaDeTeste.Inicio é 08/12/2026 às 11:30 em Palmas (UTC-3).
[Collection(ApiCollection.Nome)]
public class LimitesDeUsoTests(ApiComPostgresFactory postgres)
{
    private const string Telefone = "5563900000002";

    private readonly IaFalsa _ia = new();

    private readonly WhatsAppFalso _whatsApp = new();

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Atender_PacientePassouDoLimite_AvisaUmaVezESemChamarAIa()
    {
        var fila = await CriarFila(ConfiguracaoAgente.Criar(mensagensPorPacientePorDia: 2));

        await Receber(fila, "wamid.limite-0001");
        await Receber(fila, "wamid.limite-0002");
        await Receber(fila, "wamid.limite-0003");
        await Receber(fila, "wamid.limite-0004");

        Assert.Equal(2, _ia.Pedidos.Count);
        Assert.Collection(
            _whatsApp.Enviadas,
            primeira => Assert.StartsWith(IaFalsa.Saudacao, primeira.Texto, StringComparison.Ordinal),
            segunda => Assert.Equal(IaFalsa.Saudacao, segunda.Texto),
            aviso => Assert.Equal(AtenderPaciente.AvisoDeLimiteDoPaciente, aviso.Texto));

        // A quarta fica gravada, sem resposta e sem handoff.
        var mensagens = await Mensagens(fila);
        Assert.Equal(4, mensagens.Count(m => m.Direcao == DirecaoMensagem.Entrada));
        Assert.Equal(AtenderPaciente.AvisoDeLimiteDoPaciente, mensagens[^2].Conteudo);
        Assert.Empty(await Handoffs(fila));
    }

    [Fact]
    public async Task Atender_DiaSeguinteNaClinica_IaVoltaAResponder()
    {
        var fila = await CriarFila(ConfiguracaoAgente.Criar(mensagensPorPacientePorDia: 1));
        await Receber(fila, "wamid.limite-0001");
        await Receber(fila, "wamid.limite-0002");
        Assert.Single(_ia.Pedidos);

        // 09/12 às 00:30 em Palmas, ainda 08/12 em parte do mundo, já é outro dia para a clínica.
        fila.Relogio.Avancar(new DateTimeOffset(2026, 12, 9, 3, 30, 0, TimeSpan.Zero) - fila.Relogio.GetUtcNow());
        await Receber(fila, "wamid.limite-0003");

        Assert.Equal(2, _ia.Pedidos.Count);
        Assert.Equal(IaFalsa.Saudacao, _whatsApp.Enviadas[^1].Texto);
    }

    [Fact]
    public async Task Atender_ClinicaPassouDoGastoDoDia_TransfereParaAEquipeSemChamarAIa()
    {
        var fila = await CriarFila(ConfiguracaoAgente.Criar(gastoDiarioMaximoUsd: 1m));
        await Gastar(fila, 1m, FilaDeTeste.Inicio);

        await Receber(fila, "wamid.limite-0001");

        Assert.Empty(_ia.Pedidos);
        var enviada = Assert.Single(_whatsApp.Enviadas).Texto;
        Assert.StartsWith(AtenderPaciente.AvisoDeLimiteDeGasto, enviada, StringComparison.Ordinal);
        Assert.Contains("conforme a LGPD", enviada, StringComparison.Ordinal);

        var handoff = Assert.Single(await Handoffs(fila));
        Assert.Equal(OrigemHandoff.LimiteDeGasto, handoff.Origem);
        Assert.Equal(AtenderPaciente.MotivoDoLimiteDeGasto, handoff.Motivo);
        Assert.Equal(SituacaoAvisoRecepcao.Pendente, handoff.AvisoARecepcao);
        await using var escopo = fila.CriarEscopoDaClinica();
        var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        Assert.Equal(EstadoConversa.AguardandoHumano, (await banco.Conversas.SingleAsync(Cancelamento)).Estado);
        Assert.True((await banco.Pacientes.SingleAsync(Cancelamento)).AceitouAvisoDePrivacidade);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.LimiteDeGasto, alerta.Tipo);
        Assert.Equal(fila.ClinicaId, alerta.ClinicaId);
        Assert.Equal("2026-12-08", alerta.Agrupador);
        Assert.Equal(TimeSpan.FromDays(1), alerta.Silencio);
        Assert.Contains("US$ 1.00", alerta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Atender_GastoAbaixoDoLimiteOuDeOntem_IaResponde()
    {
        var fila = await CriarFila(ConfiguracaoAgente.Criar(gastoDiarioMaximoUsd: 1m));
        await Gastar(fila, 0.99m, FilaDeTeste.Inicio);
        await Gastar(fila, 5m, FilaDeTeste.Inicio.AddDays(-1));

        await Receber(fila, "wamid.limite-0001");

        Assert.Single(_ia.Pedidos);
        Assert.Empty(await Handoffs(fila));
        Assert.Empty(fila.Alertas.Recebidos);
    }

    [Fact]
    public async Task Atender_PacienteEClinicaNoLimite_ValeODoPacienteSemHandoff()
    {
        var fila = await CriarFila(ConfiguracaoAgente.Criar(mensagensPorPacientePorDia: 1, gastoDiarioMaximoUsd: 1m));
        await Receber(fila, "wamid.limite-0001");
        await Gastar(fila, 1m, FilaDeTeste.Inicio);

        await Receber(fila, "wamid.limite-0002");

        Assert.Equal(AtenderPaciente.AvisoDeLimiteDoPaciente, _whatsApp.Enviadas[^1].Texto);
        Assert.Empty(await Handoffs(fila));
    }

    private async Task<FilaDeTeste> CriarFila(ConfiguracaoAgente agente)
    {
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: services =>
        {
            services.AddApplication();
            services.AddSingleton<IWhatsAppGateway>(_whatsApp);
            services.AddSingleton<ILlmClient>(_ia);
        });

        await using var escopo = fila.CriarEscopoDaClinica();
        var banco = escopo.ServiceProvider.GetRequiredService<IAppDbContext>();
        (await banco.CarregarClinicaAtualAsync(Cancelamento)).ConfigurarAgente(agente);
        await banco.SaveChangesAsync(Cancelamento);

        return fila;
    }

    /// <summary>Uma mensagem enviada pelo paciente agora, pelo relógio do teste.</summary>
    private static async Task Receber(FilaDeTeste fila, string wamid)
    {
        fila.Relogio.Avancar(TimeSpan.FromMinutes(1));
        var mensagem = new MensagemRecebida(wamid, WebhookDeTeste.PhoneNumberId, Telefone, "text", "Oi", fila.Relogio.GetUtcNow());

        await using var escopo = fila.CriarEscopoDaClinica();
        await escopo.ServiceProvider.GetRequiredService<IProcessarMensagemRecebida>().ExecutarAsync([mensagem], Cancelamento);
    }

    private static async Task Gastar(FilaDeTeste fila, decimal usd, DateTimeOffset quando)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        await escopo.ServiceProvider.GetRequiredService<IRegistroDeUso>()
            .SomarAsync(IncrementoDeUso.DaIa(1_000, 100, 0, 0, usd), quando, Cancelamento);
    }

    private static async Task<List<Mensagem>> Mensagens(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Mensagens.AsNoTracking()
            .OrderBy(m => m.CriadaEm)
            .ToListAsync(Cancelamento);
    }

    private static async Task<List<Handoff>> Handoffs(FilaDeTeste fila)
    {
        await using var escopo = fila.CriarEscopoDaClinica();
        return await escopo.ServiceProvider.GetRequiredService<IAppDbContext>().Handoffs.AsNoTracking().ToListAsync(Cancelamento);
    }
}
