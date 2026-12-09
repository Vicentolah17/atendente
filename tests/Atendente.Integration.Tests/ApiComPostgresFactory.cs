using Atendente.Application.Tenancy;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.WhatsApp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Atendente.Integration.Tests;

/// <summary>
/// A mesma Api do <see cref="ApiFactory"/>, mas com um Postgres de verdade num container
/// descartável, criado com as migrations do projeto. Precisa do Docker rodando.
/// Já sai com uma clínica dona do número usado pelos webhooks de teste.
/// </summary>
public sealed class ApiComPostgresFactory : ApiFactory, IAsyncLifetime
{
    // Cada teste com banco próprio deixa conexões ociosas no pool do Npgsql (um pool por banco).
    // O padrão do Postgres, 100 conexões, acaba antes dos testes.
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18")
        .WithCommand("-c", "max_connections=500")
        .Build();

    protected override string ConnectionStringPostgres => _postgres.GetConnectionString();

    /// <summary>A clínica do número <see cref="WebhookDeTeste.PhoneNumberId"/>.</summary>
    public Guid ClinicaId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync(TestContext.Current.CancellationToken);

        await using var escopo = Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        await contexto.Database.MigrateAsync(TestContext.Current.CancellationToken);

        ClinicaId = await ClinicasDeTeste.CadastrarAsync(Services, WebhookDeTeste.PhoneNumberId);
    }

    /// <summary>Escopo com a clínica de teste definida, para ler e gravar dados dela.</summary>
    public AsyncServiceScope CriarEscopoDaClinica(Guid? clinicaId = null)
    {
        var escopo = Services.CreateAsyncScope();
        escopo.ServiceProvider.GetRequiredService<ITenantContext>().Definir(clinicaId ?? ClinicaId);
        return escopo;
    }

    /// <summary>
    /// Cria um banco novo e vazio no mesmo container, já com as migrations, e devolve a connection string.
    /// Para testes que precisam de uma fila só deles, sem as mensagens gravadas por outros testes.
    /// </summary>
    public async Task<string> CriarBancoVazioAsync()
    {
        var nome = $"teste_{Guid.NewGuid():N}";
        await using (var conexao = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await conexao.OpenAsync(TestContext.Current.CancellationToken);
            await using var comando = new NpgsqlCommand($"CREATE DATABASE {nome}", conexao);
            await comando.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = nome }.ToString();
        var opcoes = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connectionString).UseSnakeCaseNamingConvention().Options;
        await using var contexto = new AppDbContext(opcoes, new TenantContext());
        await contexto.Database.MigrateAsync(TestContext.Current.CancellationToken);

        return connectionString;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
