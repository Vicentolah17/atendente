using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Atendente.Integration.Tests;

/// <summary>
/// Sobe a Api inteira em memória, com configuração fictícia, para testes por HTTP.
/// O banco aqui é de mentira: serve para testes que não chegam a gravar nada.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string VerifyToken = "verify-token-de-teste";
    public const string AppSecret = "app-secret-de-teste";

    protected virtual string ConnectionStringPostgres =>
        "Host=localhost;Database=atendente_testes;Username=teste;Password=teste";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:Postgres", ConnectionStringPostgres);
        builder.UseSetting("WhatsApp:VerifyToken", VerifyToken);
        builder.UseSetting("WhatsApp:AppSecret", AppSecret);
        builder.UseSetting("WhatsApp:AccessToken", "access-token-de-teste");
        builder.UseSetting("WhatsApp:PhoneNumberId", "123456789012345");
        builder.UseSetting("WhatsApp:GraphApiVersion", "v26.0");
    }
}

// Todos os testes que sobem a Api ficam numa coleção só, que roda em sequência: subir
// várias Apis em paralelo faria o logger global do Serilog ser configurado duas vezes ao mesmo tempo.
[CollectionDefinition(Nome)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>, ICollectionFixture<ApiComPostgresFactory>
{
    public const string Nome = "Api";
}
