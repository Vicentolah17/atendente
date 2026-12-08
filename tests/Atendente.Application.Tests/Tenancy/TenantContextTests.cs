using Atendente.Application.Tenancy;

namespace Atendente.Application.Tests.Tenancy;

public class TenantContextTests
{
    private static readonly Guid ClinicaA = Guid.Parse("0193f0a0-0000-7000-8000-00000000000a");
    private static readonly Guid ClinicaB = Guid.Parse("0193f0a0-0000-7000-8000-00000000000b");

    [Fact]
    public void EstaDefinido_ContextoNovo_DevolveFalse()
    {
        Assert.False(new TenantContext().EstaDefinido);
    }

    [Fact]
    public void ClinicaId_SemDefinir_LancaTenantNaoDefinidoException()
    {
        var tenant = new TenantContext();

        Assert.Throws<TenantNaoDefinidoException>(() => tenant.ClinicaId);
    }

    [Fact]
    public void ClinicaId_DepoisDeDefinir_DevolveAClinica()
    {
        var tenant = new TenantContext();

        tenant.Definir(ClinicaA);

        Assert.True(tenant.EstaDefinido);
        Assert.Equal(ClinicaA, tenant.ClinicaId);
    }

    [Fact]
    public void Definir_MesmaClinicaDuasVezes_Aceita()
    {
        var tenant = new TenantContext();
        tenant.Definir(ClinicaA);

        tenant.Definir(ClinicaA);

        Assert.Equal(ClinicaA, tenant.ClinicaId);
    }

    [Fact]
    public void Definir_OutraClinicaNoMesmoEscopo_LancaInvalidOperationExceptionEMantemAPrimeira()
    {
        var tenant = new TenantContext();
        tenant.Definir(ClinicaA);

        Assert.Throws<InvalidOperationException>(() => tenant.Definir(ClinicaB));
        Assert.Equal(ClinicaA, tenant.ClinicaId);
    }

    [Fact]
    public void Definir_GuidVazio_LancaArgumentException()
    {
        var tenant = new TenantContext();

        Assert.Throws<ArgumentException>(() => tenant.Definir(Guid.Empty));
        Assert.False(tenant.EstaDefinido);
    }
}
