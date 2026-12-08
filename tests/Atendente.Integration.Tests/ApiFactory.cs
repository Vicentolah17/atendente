using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Atendente.Integration.Tests;

/// <summary>
/// Sobe a Api inteira em memória, com configuração fictícia, para testes por HTTP.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string VerifyToken = "verify-token-de-teste";
    public const string AppSecret = "app-secret-de-teste";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:Postgres", "Host=localhost;Database=atendente_testes;Username=teste;Password=teste");
        builder.UseSetting("WhatsApp:VerifyToken", VerifyToken);
        builder.UseSetting("WhatsApp:AppSecret", AppSecret);
        builder.UseSetting("WhatsApp:AccessToken", "access-token-de-teste");
        builder.UseSetting("WhatsApp:PhoneNumberId", "123456789012345");
        builder.UseSetting("WhatsApp:GraphApiVersion", "v26.0");
    }
}

// Uma única Api compartilhada entre as classes de teste: subir várias em paralelo
// faria o logger global do Serilog ser configurado duas vezes ao mesmo tempo.
[CollectionDefinition(Nome)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Nome = "Api";
}
