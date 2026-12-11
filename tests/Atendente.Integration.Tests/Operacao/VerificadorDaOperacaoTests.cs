using System.Collections.Concurrent;
using Atendente.Application.Operacao;
using Atendente.Domain.Atendimento;
using Atendente.Infrastructure.Operacao;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Operacao;

// Filas travadas viram alerta; e o texto que o enviador monta, com o nome da clínica.
[Collection(ApiCollection.Nome)]
public class VerificadorDaOperacaoTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Verificar_MensagemAtrasadaAlemDoLimite_AlertaFilaTravadaDaClinica()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await fila.EnfileirarAsync();

        fila.Relogio.Avancar(TimeSpan.FromMinutes(9));
        await Verificador(fila).VerificarAsync(Cancelamento);
        Assert.Empty(fila.Alertas.Recebidos);

        fila.Relogio.Avancar(TimeSpan.FromMinutes(2));
        await Verificador(fila).VerificarAsync(Cancelamento);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.FilaTravada, alerta.Tipo);
        Assert.Equal(fila.ClinicaId, alerta.ClinicaId);
        Assert.Equal("mensagens", alerta.Agrupador);
        Assert.StartsWith("1 mensagem(ns) de pacientes esperando", alerta.Detalhe, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verificar_MensagemJaProcessada_NaoAlerta()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await fila.EnfileirarAsync();
        await fila.Servicos.GetRequiredService<Infrastructure.Mensageria.ProcessadorDaFila>().ProcessarProximaAsync(Cancelamento);

        fila.Relogio.Avancar(TimeSpan.FromHours(1));
        await Verificador(fila).VerificarAsync(Cancelamento);

        Assert.Empty(fila.Alertas.Recebidos);
    }

    [Fact]
    public async Task Verificar_AvisoDaRecepcaoAtrasado_AlertaFilaTravadaDosAvisos()
    {
        var fila = await FilaDeTeste.CriarAsync(postgres);
        await using (var escopo = fila.CriarEscopoDaClinica())
        {
            var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            var agora = fila.Relogio.GetUtcNow();
            var paciente = Paciente.Registrar("5563900000001", OrigemContato.WhatsApp, agora);
            var conversa = Conversa.Iniciar(paciente, agora);
            conversa.RegistrarMensagemDoPaciente(agora);
            conversa.TransferirParaHumano("Reclamação.", agora);
            contexto.Pacientes.Add(paciente);
            contexto.Conversas.Add(conversa);
            await contexto.SaveChangesAsync(Cancelamento);
        }

        fila.Relogio.Avancar(TimeSpan.FromMinutes(11));
        await Verificador(fila).VerificarAsync(Cancelamento);

        var alerta = Assert.Single(fila.Alertas.Recebidos);
        Assert.Equal(TipoDeAlerta.FilaTravada, alerta.Tipo);
        Assert.Equal("avisos-da-recepcao", alerta.Agrupador);
    }

    [Fact]
    public async Task Enviar_AlertaDaClinica_TextoTemONomeDaClinicaETipo()
    {
        var canal = new CanalDeTeste();
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: s => s.AddSingleton<ICanalDeAlertas>(canal));

        await fila.Servicos.GetRequiredService<EnviadorDeAlertas>()
            .EnviarAsync(new Alerta(TipoDeAlerta.FalhaNaEntrega, fila.ClinicaId, "A Meta não entregou."), Cancelamento);

        var texto = Assert.Single(canal.Textos);
        Assert.Equal(
            $"""
            Atendente: mensagem não entregue
            Clínica: Clínica Fictícia ({fila.ClinicaId})
            A Meta não entregou.
            2026-12-08 14:30 UTC
            """,
            texto);
    }

    [Fact]
    public async Task Enviar_CanalFalha_NaoLanca()
    {
        var canal = new CanalDeTeste { FalharCom = new HttpRequestException("fora do ar") };
        var fila = await FilaDeTeste.CriarAsync(postgres, configurar: s => s.AddSingleton<ICanalDeAlertas>(canal));

        await fila.Servicos.GetRequiredService<EnviadorDeAlertas>()
            .EnviarAsync(new Alerta(TipoDeAlerta.FilaTravada, null, "Plataforma."), Cancelamento);

        Assert.Empty(canal.Textos);
    }

    private static VerificadorDaOperacao Verificador(FilaDeTeste fila) =>
        fila.Servicos.GetRequiredService<VerificadorDaOperacao>();

    private sealed class CanalDeTeste : ICanalDeAlertas
    {
        public ConcurrentQueue<string> Textos { get; } = new();

        public Exception? FalharCom { get; init; }

        public Task EnviarAsync(string texto, CancellationToken cancellationToken)
        {
            if (FalharCom is not null)
            {
                throw FalharCom;
            }

            Textos.Enqueue(texto);
            return Task.CompletedTask;
        }
    }
}
