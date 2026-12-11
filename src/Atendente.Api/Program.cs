using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Atendente.Api.Autenticacao;
using Atendente.Api.Controllers;
using Atendente.Api.Filters;
using Atendente.Application;
using Atendente.Application.Acesso;
using Atendente.Infrastructure;
using Atendente.Infrastructure.Acesso;
using Atendente.Infrastructure.Persistencia.Seed;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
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

    // Em produção a Api fica atrás de um proxy com HTTPS. O IP de quem chamou e o https chegam nos
    // cabeçalhos X-Forwarded-*, aceitos só de dentro da rede do proxy (ProxyReverso:Rede, ex.: 172.30.0.0/24).
    // Sem isso, todo login viria do IP do proxy e o limite de tentativas por IP valeria para todos juntos.
    var redeDoProxy = builder.Configuration["ProxyReverso:Rede"] is { Length: > 0 } rede ? System.Net.IPNetwork.Parse(rede) : (System.Net.IPNetwork?)null;
    if (redeDoProxy is { } redeConfiavel)
    {
        builder.Services.Configure<ForwardedHeadersOptions>(opcoes =>
        {
            opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            opcoes.KnownIPNetworks.Add(redeConfiavel);
        });
    }

    builder.Services.AddHealthChecks()
        .AddNpgSql(connectionStringPostgres, name: "postgres", tags: ["db"], timeout: TimeSpan.FromSeconds(3));

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration, connectionStringPostgres);

    // API administrativa: JWT com os papéis Admin e Clinica.
    builder.Services.AddOptions<AutenticacaoOptions>()
        .Bind(builder.Configuration.GetSection(AutenticacaoOptions.Secao))
        .ValidateOnStart();
    builder.Services.AddSingleton<IValidateOptions<AutenticacaoOptions>, AutenticacaoOptionsValidator>();
    builder.Services.AddSingleton<IEmissorDeToken, EmissorDeTokenJwt>();

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<AutenticacaoOptions>>((jwt, autenticacao) =>
        {
            var configuracao = autenticacao.Value;

            // As claims ficam com os nomes do token ("sub", "role"), sem a tradução para os nomes longos do .NET.
            jwt.MapInboundClaims = false;
            jwt.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = configuracao.Emissor,
                ValidAudience = configuracao.Audiencia,
                IssuerSigningKey = EmissorDeTokenJwt.ChaveDeAssinatura(configuracao),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                NameClaimType = ClaimsDoUsuario.Id,
                RoleClaimType = ClaimsDoUsuario.Papel,
                ClockSkew = TimeSpan.FromSeconds(30),
            };
        });

    // Fechado por padrão: rota sem [AllowAnonymous] exige login.
    builder.Services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

    builder.Services.AddRateLimiter(limites =>
    {
        limites.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limites.AddPolicy(AutenticacaoController.PoliticaDeLogin, contexto =>
        {
            var tentativas = contexto.RequestServices.GetRequiredService<IOptions<AutenticacaoOptions>>().Value.TentativasDeLoginPorMinuto;
            return RateLimitPartition.GetFixedWindowLimiter(
                contexto.Connection.RemoteIpAddress?.ToString() ?? "sem-ip",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = tentativas, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
        });
    });

    // Enums entram e saem como texto ("Ativa", "Solicitacao"), não como número.
    builder.Services.AddControllers()
        .AddJsonOptions(json => json.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
    builder.Services.AddScoped<ValidarAssinaturaWhatsAppFilter>();
    builder.Services.AddOpenApi();

    var app = builder.Build();

    if (redeDoProxy is not null)
    {
        app.UseForwardedHeaders();
    }

    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();

        // Clínicas fictícias para testar à mão. Precisa do banco já criado (dotnet ef database update).
        await using var escopo = app.Services.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<SeedDeDesenvolvimento>().ExecutarAsync(app.Lifetime.ApplicationStopping);
    }

    // O primeiro Admin, se ainda não existe nenhum e AdminInicial está configurado.
    await using (var escopo = app.Services.CreateAsyncScope())
    {
        await escopo.ServiceProvider.GetRequiredService<GarantirAdminInicial>().ExecutarAsync(app.Lifetime.ApplicationStopping);
    }

    app.UseHttpsRedirection();

    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();

    app.MapHealthChecks("/health").AllowAnonymous();
    app.MapControllers();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    // HostAbortedException é lançada de propósito pelas ferramentas do EF Core e não é erro.
    Log.Fatal(ex, "A aplicação parou por um erro inesperado");

    // Código de saída diferente de zero: o Docker e quem monitora o contêiner precisam ver que foi falha.
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
