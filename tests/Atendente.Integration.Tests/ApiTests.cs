namespace Atendente.Integration.Tests;

public class ApiTests
{
    [Fact]
    public void Program_ReferenciadoPeloProjetoDeTeste_PertenceAoAssemblyDaApi()
    {
        var assembly = typeof(Program).Assembly;

        Assert.Equal("Atendente.Api", assembly.GetName().Name);
    }
}
