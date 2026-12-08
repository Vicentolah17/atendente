using Atendente.Domain.Clinicas;
using Atendente.Domain.Mensageria;
using Atendente.Infrastructure.Persistencia;
using Atendente.Infrastructure.Persistencia.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Atendente.Integration.Tests.Persistencia;

// Nenhum destes testes abre conexão com o Postgres: só leem o modelo que o EF Core montou.
[Collection(ApiCollection.Nome)]
public class AppDbContextTests(ApiFactory api)
{
    [Fact]
    public void Migrations_ModeloAtual_NaoTemMudancaSemMigration()
    {
        using var escopo = api.Services.CreateScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.False(
            contexto.Database.HasPendingModelChanges(),
            "O modelo mudou sem migration. Rode: dotnet ef migrations add <Nome> --project src/Atendente.Infrastructure --startup-project src/Atendente.Api --output-dir Persistencia/Migrations");
    }

    [Fact]
    public void MensagemEntrada_Wamid_TemIndiceUnico()
    {
        var entidade = ObterEntidade();

        var indice = Assert.Single(
            entidade.GetIndexes(),
            i => i.Properties.Count == 1 && i.Properties[0].Name == nameof(MensagemEntrada.Wamid));
        Assert.True(indice.IsUnique);
    }

    [Fact]
    public void MensagemEntrada_Tabela_UsaNomesEmSnakeCase()
    {
        var entidade = ObterEntidade();

        Assert.Equal("mensagens_entrada", entidade.GetTableName());
        Assert.Equal("proximo_processamento_em", entidade.FindProperty(nameof(MensagemEntrada.ProximoProcessamentoEm))!.GetColumnName());
    }

    [Fact]
    public void MensagemEntrada_PayloadBruto_GuardadoComoJsonb()
    {
        var entidade = ObterEntidade();

        Assert.Equal("jsonb", entidade.FindProperty(nameof(MensagemEntrada.PayloadBruto))!.GetColumnType());
    }

    [Fact]
    public void MensagemEntrada_Status_GuardadoComoTexto()
    {
        var entidade = ObterEntidade();

        Assert.Equal(typeof(string), entidade.FindProperty(nameof(MensagemEntrada.Status))!.GetProviderClrType());
    }

    [Fact]
    public void Modelo_EntidadesDeClinica_TodasTemOFiltroDeClinica()
    {
        using var escopo = api.Services.CreateScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        // Vale para as entidades de hoje e as futuras: quem implementa IPertenceAClinica é filtrado.
        var semFiltro = contexto.Model.GetEntityTypes()
            .Where(t => typeof(IPertenceAClinica).IsAssignableFrom(t.ClrType))
            .Where(t => t.FindDeclaredQueryFilter(FiltroDeClinica.Nome) is null)
            .Select(t => t.ClrType.Name);

        Assert.Empty(semFiltro);
    }

    private Microsoft.EntityFrameworkCore.Metadata.IEntityType ObterEntidade()
    {
        using var escopo = api.Services.CreateScope();
        var contexto = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        return contexto.Model.FindEntityType(typeof(MensagemEntrada))!;
    }
}
