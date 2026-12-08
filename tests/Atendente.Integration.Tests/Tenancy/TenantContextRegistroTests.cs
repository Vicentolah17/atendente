using Atendente.Application;
using Atendente.Application.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Tenancy;

public class TenantContextRegistroTests
{
    [Fact]
    public void AddApplication_DoisEscopos_CadaUmTemOSeuTenant()
    {
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider(validateScopes: true);
        using var escopoDaClinicaA = provider.CreateScope();
        using var escopoNovo = provider.CreateScope();

        escopoDaClinicaA.ServiceProvider.GetRequiredService<ITenantContext>().Definir(Guid.CreateVersion7());

        Assert.False(escopoNovo.ServiceProvider.GetRequiredService<ITenantContext>().EstaDefinido);
    }

    [Fact]
    public void AddApplication_MesmoEscopo_DevolveSempreOMesmoTenant()
    {
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider(validateScopes: true);
        using var escopo = provider.CreateScope();

        Assert.Same(
            escopo.ServiceProvider.GetRequiredService<ITenantContext>(),
            escopo.ServiceProvider.GetRequiredService<ITenantContext>());
    }

    [Fact]
    public void AddApplication_ForaDeEscopo_NaoEntregaTenant()
    {
        using var provider = new ServiceCollection().AddApplication().BuildServiceProvider(validateScopes: true);

        // Sem escopo não existe "clínica atual": pedir o tenant direto da raiz é erro.
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ITenantContext>());
    }
}
