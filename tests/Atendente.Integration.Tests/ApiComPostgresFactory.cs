using Atendente.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace Atendente.Integration.Tests;

/// <summary>
/// A mesma Api do <see cref="ApiFactory"/>, mas com um Postgres de verdade num container
/// descartável, criado com as migrations do projeto. Precisa do Docker rodando.
/// </summary>
public sealed class ApiComPostgresFactory : ApiFactory, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18").Build();

    protected override string ConnectionStringPostgres => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync(TestContext.Current.CancellationToken);

        await using var escopo = Services.CreateAsyncScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        await contexto.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
