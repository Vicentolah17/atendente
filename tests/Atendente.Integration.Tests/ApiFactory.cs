using Atendente.Infrastructure.Conversas;
using Atendente.Infrastructure.Mensageria;
using Atendente.Infrastructure.Operacao;
using Atendente.Infrastructure.Privacidade;
using Atendente.Infrastructure.Recepcao;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Atendente.Integration.Tests;

/// <summary>
/// Sobe a Api inteira em memória, com configuração fictícia, para testes por HTTP.
/// O banco aqui é de mentira: serve para testes que não chegam a gravar nada.
/// O worker da fila fica desligado, para os testes enxergarem as mensagens como o webhook as deixou.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    public const string VerifyToken = "verify-token-de-teste";
    public const string AppSecret = "app-secret-de-teste";

    public const string ChaveDeAssinatura = "chave-de-assinatura-ficticia-so-para-testes-0001";

    protected virtual string ConnectionStringPostgres =>
        "Host=localhost;Database=atendente_testes;Username=teste;Password=teste";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:Postgres", ConnectionStringPostgres);
        builder.UseSetting("WhatsApp:VerifyToken", VerifyToken);
        builder.UseSetting("WhatsApp:AppSecret", AppSecret);
        builder.UseSetting("WhatsApp:GraphApiVersion", "v26.0");
        builder.UseSetting("Llm:ApiKey", "chave-anthropic-ficticia");
        builder.UseSetting("Autenticacao:ChaveDeAssinatura", ChaveDeAssinatura);

        // Os testes fazem muitos logins seguidos do mesmo "IP"; o limite tem teste próprio.
        builder.UseSetting("Autenticacao:TentativasDeLoginPorMinuto", "1000");

        builder.ConfigureTestServices(services =>
        {
            var worker = services.Single(s =>
                s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(WorkerDaFila));
            services.Remove(worker);
            services.Remove(services.Single(s =>
                s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(WorkerDeAvisosDaRecepcao)));
            services.Remove(services.Single(s =>
                s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(WorkerDeConversasInativas)));
            services.Remove(services.Single(s =>
                s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(WorkerDeRetencao)));
            services.Remove(services.Single(s =>
                s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(WorkerDaOperacao)));

            // Chaves só em memória: os testes não tocam nas chaves de verdade guardadas na máquina.
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        });
    }
}

// Todos os testes que sobem a Api ficam numa coleção só, que roda em sequência: subir
// várias Apis em paralelo faria o logger global do Serilog ser configurado duas vezes ao mesmo tempo.
[CollectionDefinition(Nome)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>, ICollectionFixture<ApiComPostgresFactory>
{
    public const string Nome = "Api";
}
