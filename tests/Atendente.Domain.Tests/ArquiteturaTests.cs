using System.Reflection;

namespace Atendente.Domain.Tests;

public class ArquiteturaTests
{
    [Fact]
    public void ReferenciasDoAssembly_CamadaDomain_NaoDependeDeOutrasCamadas()
    {
        var domain = Assembly.Load("Atendente.Domain");

        var referenciasDoProjeto = domain.GetReferencedAssemblies()
            .Select(referencia => referencia.Name)
            .Where(nome => nome?.StartsWith("Atendente.", StringComparison.Ordinal) == true);

        Assert.Empty(referenciasDoProjeto);
    }
}
