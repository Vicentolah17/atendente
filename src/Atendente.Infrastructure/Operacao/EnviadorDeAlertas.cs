using System.Globalization;
using Atendente.Application.Operacao;
using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Atendente.Infrastructure.Operacao;

/// <summary>
/// Esvazia a fila de alertas: põe o nome da clínica, monta o texto e manda pelo canal configurado.
/// Um alerta que não sai vai para o log; o envio não é repetido.
/// </summary>
public sealed class EnviadorDeAlertas(
    AlertasDoOperador alertas,
    IServiceScopeFactory escopos,
    TimeProvider relogio,
    ILogger<EnviadorDeAlertas> logger) : BackgroundService
{
    /// <summary>O texto que chega ao operador, sem formatação, para ler no celular.</summary>
    public static string MontarTexto(Alerta alerta, string? nomeDaClinica, DateTimeOffset quando)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        var clinica = alerta.ClinicaId is { } id
            ? $"Clínica: {nomeDaClinica ?? "não encontrada"} ({id})"
            : "Plataforma";

        return $"""
            Atendente: {Titulo(alerta.Tipo)}
            {clinica}
            {alerta.Detalhe}
            {quando.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC
            """;
    }

    /// <summary>Manda um alerta. Falha no envio vai para o log, nunca para quem chamou.</summary>
    public async Task EnviarAsync(Alerta alerta, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alerta);
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            string? nome = null;
            if (alerta.ClinicaId is { } clinicaId)
            {
                // A tabela de clínicas não tem filtro de tenant: o nome sai sem definir clínica no escopo.
                nome = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Clinicas
                    .Where(c => c.Id == clinicaId)
                    .Select(c => c.Nome)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var texto = MontarTexto(alerta, nome, relogio.GetUtcNow());
            await escopo.ServiceProvider.GetRequiredService<ICanalDeAlertas>().EnviarAsync(texto, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "O alerta {Tipo} da clínica {ClinicaId} não foi enviado ao operador", alerta.Tipo, alerta.ClinicaId);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var alerta in alertas.Pendentes.ReadAllAsync(stoppingToken))
            {
                await EnviarAsync(alerta, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // A aplicação está parando.
        }
    }

    private static string Titulo(TipoDeAlerta tipo) => tipo switch
    {
        TipoDeAlerta.FalhaNoAtendimento => "falha no atendimento",
        TipoDeAlerta.PacienteSemResposta => "paciente sem resposta",
        TipoDeAlerta.FalhaNaEntrega => "mensagem não entregue",
        TipoDeAlerta.RecepcaoNaoAvisada => "recepção não avisada de um handoff",
        TipoDeAlerta.FilaTravada => "fila travada",
        TipoDeAlerta.LimiteDeGasto => "limite de gasto atingido",
        _ => tipo.ToString(),
    };
}
