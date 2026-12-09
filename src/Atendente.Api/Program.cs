using Atendente.Api.Filters;
using Atendente.Application;
using Atendente.Infrastructure;
using Atendente.Infrastructure.Persistencia.Seed;
using Serilog;
using Serilog.Formatting.Compact;

// Logger provisório: registra falhas que acontecem antes de o host terminar de subir.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddSerilog((services, configuracao) =>
    {
        configuracao
            .ReadFrom.Configuration(builder.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext();

        if (builder.Environment.IsDevelopment())
        {
            configuracao.WriteTo.Console(
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj} {Properties:j}{NewLine}{Exception}");
        }
        else
        {
            configuracao.WriteTo.Console(new RenderedCompactJsonFormatter());
        }
    });

    var connectionStringPostgres = builder.Configuration.GetConnectionString("Postgres")
        ?? throw new InvalidOperationException(
            "ConnectionStrings:Postgres não configurada. Em desenvolvimento, use dotnet user-secrets.");

    builder.Services.AddHealthChecks()
        .AddNpgSql(connectionStringPostgres, name: "postgres", tags: ["db"], timeout: TimeSpan.FromSeconds(3));

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration, connectionStringPostgres);

    builder.Services.AddControllers();
    builder.Services.AddScoped<ValidarAssinaturaWhatsAppFilter>();
    builder.Services.AddOpenApi();

    var app = builder.Build();

    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();

        // Clínicas fictícias para testar à mão. Precisa do banco já criado (dotnet ef database update).
        await using var escopo = app.Services.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<SeedDeDesenvolvimento>().ExecutarAsync(app.Lifetime.ApplicationStopping);
    }

    app.UseHttpsRedirection();

    app.UseAuthorization();

    app.MapHealthChecks("/health");
    app.MapControllers();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // HostAbortedException é lançada de propósito pelas ferramentas do EF Core e não é erro.
    Log.Fatal(ex, "A aplicação parou por um erro inesperado");
}
finally
{
    Log.CloseAndFlush();
}
