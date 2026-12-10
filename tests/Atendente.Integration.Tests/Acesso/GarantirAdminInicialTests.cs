using Atendente.Domain.Acesso;
using Atendente.Infrastructure.Acesso;
using Atendente.Infrastructure.Persistencia;
using Atendente.Integration.Tests.Mensageria;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Acesso;

// O primeiro Admin, criado na subida a partir da configuração, num banco só do teste.
[Collection(ApiCollection.Nome)]
public class GarantirAdminInicialTests(ApiComPostgresFactory postgres)
{
    private static CancellationToken Cancelamento => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Executar_SemAdminEComConfiguracao_CriaOAdmin()
    {
        var fila = await CriarFila("Operador@Exemplo.Example", "senha-ficticia-do-admin");

        await Executar(fila);
        await Executar(fila);

        var admin = Assert.Single(await Usuarios(fila));
        Assert.Equal("operador@exemplo.example", admin.Email);
        Assert.Equal(Papel.Admin, admin.Papel);
        Assert.DoesNotContain("senha-ficticia-do-admin", admin.SenhaHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Executar_SemConfiguracao_NaoCriaNada()
    {
        var fila = await CriarFila(email: null, senha: null);

        await Executar(fila);

        Assert.Empty(await Usuarios(fila));
    }

    [Theory]
    [InlineData("email-invalido", "senha-ficticia-do-admin")]
    [InlineData("operador@exemplo.example", "curta")]
    [InlineData("operador@exemplo.example", null)]
    public async Task Executar_ConfiguracaoInvalida_LancaSemCriar(string? email, string? senha)
    {
        var fila = await CriarFila(email, senha);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Executar(fila));
        Assert.Empty(await Usuarios(fila));
    }

    private Task<FilaDeTeste> CriarFila(string? email, string? senha) =>
        FilaDeTeste.CriarAsync(postgres, configuracaoExtra: new()
        {
            [$"{AdminInicialOptions.Secao}:Email"] = email,
            [$"{AdminInicialOptions.Secao}:Senha"] = senha,
        });

    private static async Task Executar(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<GarantirAdminInicial>().ExecutarAsync(Cancelamento);
    }

    private static async Task<List<Usuario>> Usuarios(FilaDeTeste fila)
    {
        await using var escopo = fila.Servicos.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Usuarios.AsNoTracking().ToListAsync(Cancelamento);
    }
}
