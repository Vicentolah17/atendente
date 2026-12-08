using System.Security.Cryptography;
using Atendente.Application.Tenancy;
using Atendente.Application.WhatsApp;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.WhatsApp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.WhatsApp;

// Token de cada clínica: gravado criptografado e entregue só para a clínica dona do número.
[Collection(ApiCollection.Nome)]
public class CredenciaisDaClinicaTests(ApiComPostgresFactory api)
{
    [Fact]
    public async Task ObterAsync_NumeroDaClinicaAtual_DevolveOTokenDescriptografado()
    {
        await using var escopo = api.CriarEscopoDaClinica();

        var credencial = await Credenciais(escopo).ObterAsync(WebhookDeTeste.PhoneNumberId, Cancelamento);

        Assert.Equal(WebhookDeTeste.PhoneNumberId, credencial.PhoneNumberId);
        Assert.Equal(ClinicasDeTeste.Token, credencial.AccessToken);
    }

    [Fact]
    public async Task ObterAsync_NumeroDeOutraClinica_LancaFalhaNoEnvio()
    {
        var outroNumero = ClinicasDeTeste.NovoPhoneNumberId();
        await ClinicasDeTeste.CadastrarAsync(api.Services, outroNumero, token: "token-da-outra-clinica");
        await using var escopo = api.CriarEscopoDaClinica();

        await Assert.ThrowsAsync<FalhaNoEnvioException>(() => Credenciais(escopo).ObterAsync(outroNumero, Cancelamento));
    }

    [Fact]
    public async Task ObterAsync_SemClinicaDefinida_LancaTenantNaoDefinido()
    {
        await using var escopo = api.Services.CreateAsyncScope();

        await Assert.ThrowsAsync<TenantNaoDefinidoException>(
            () => Credenciais(escopo).ObterAsync(WebhookDeTeste.PhoneNumberId, Cancelamento));
    }

    [Fact]
    public async Task Cadastro_TokenDaClinica_FicaCriptografadoNoBanco()
    {
        var numero = ClinicasDeTeste.NovoPhoneNumberId();
        await ClinicasDeTeste.CadastrarAsync(api.Services, numero, token: "token-que-nao-pode-aparecer");
        await using var escopo = api.Services.CreateAsyncScope();

        var gravado = await escopo.ServiceProvider.GetRequiredService<AppDbContext>().NumerosWhatsApp
            .Where(n => n.PhoneNumberId == numero)
            .Select(n => n.TokenCriptografado)
            .SingleAsync(Cancelamento);

        Assert.DoesNotContain("token-que-nao-pode-aparecer", gravado);
    }

    [Fact]
    public void Revelar_TextoProtegido_DevolveOTokenOriginal()
    {
        var protetor = new ProtetorDeToken(new EphemeralDataProtectionProvider());

        Assert.Equal("token-ficticio", protetor.Revelar(protetor.Proteger("token-ficticio")));
    }

    [Fact]
    public void Revelar_TextoAlterado_LancaCryptographicException()
    {
        var protetor = new ProtetorDeToken(new EphemeralDataProtectionProvider());
        var protegido = protetor.Proteger("token-ficticio");
        var alterado = (protegido[0] == 'A' ? "B" : "A") + protegido[1..];

        Assert.ThrowsAny<CryptographicException>(() => protetor.Revelar(alterado));
    }

    [Fact]
    public void Revelar_ChavesDeOutraInstalacao_LancaCryptographicException()
    {
        var protegido = new ProtetorDeToken(new EphemeralDataProtectionProvider()).Proteger("token-ficticio");
        var outraInstalacao = new ProtetorDeToken(new EphemeralDataProtectionProvider());

        Assert.ThrowsAny<CryptographicException>(() => outraInstalacao.Revelar(protegido));
    }

    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    private static ICredenciaisWhatsApp Credenciais(AsyncServiceScope escopo) =>
        escopo.ServiceProvider.GetRequiredService<ICredenciaisWhatsApp>();
}
