using System.Reflection;

namespace Atendente.Application.Tests;

public class ArquiteturaTests
{
    [Fact]
    public void ReferenciasDoAssembly_CamadaApplication_NaoDependeDeInfrastructureNemApi()
    {
        var application = Assembly.Load("Atendente.Application");
        string[] camadasProibidas = ["Atendente.Infrastructure", "Atendente.Api"];

        var referencias = application.GetReferencedAssemblies().Select(referencia => referencia.Name);

        Assert.DoesNotContain(referencias, nome => camadasProibidas.Contains(nome));
    }
}
